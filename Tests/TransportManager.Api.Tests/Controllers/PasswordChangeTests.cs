using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Controllers;

public sealed class PasswordChangeTests
{
    private const string CurrentPassword = "Trenutna1!";
    private const string NewPassword = "NovaLozinka7#";
    private const string WrongPassword = "Pogresna9?";
    private const string AuthenticationCookieName = "__Host-TransportManager.Auth";
    private const string ConfirmationMismatchMessage = "Nova lozinka i potvrda lozinke se ne podudaraju.";
    private const string PolicyViolationMessage = "Lozinka mora imati najmanje 8 karaktera, najmanje jedno veliko slovo, jedno malo slovo, jednu cifru i jedan specijalni karakter.";
    private const string CurrentPasswordIncorrectMessage = "Trenutna lozinka nije ispravna.";
    private const string PasswordUnchangedMessage = "Nova lozinka mora biti različita od trenutne lozinke.";
    private const string ChangeLockedMessage = "Previše neuspešnih pokušaja. Promena lozinke i prijava su privremeno onemogućene. Pokušajte ponovo za 15 minuta.";

    [Fact]
    public async Task Successful_change_requires_new_sign_in_with_new_password()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, CurrentPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync("/api/application/access")).StatusCode);

        var response = await ChangePasswordAsync(client, CurrentPassword, NewPassword, NewPassword);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var clearedCookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), value =>
            value.StartsWith($"{AuthenticationCookieName}=", StringComparison.Ordinal));
        Assert.Contains("expires=Thu, 01 Jan 1970", clearedCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/session")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/application/access")).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(client, CurrentPassword)).StatusCode);

        var newSignIn = await SignInAsync(client, NewPassword);
        Assert.Equal(HttpStatusCode.OK, newSignIn.StatusCode);
        var session = await newSignIn.Content.ReadFromJsonAsync<CurrentSessionDto>();
        Assert.NotNull(session);
        Assert.False(session.RequiresPasswordChange);
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync("/api/application/access")).StatusCode);
    }

    [Fact]
    public async Task Successful_change_revokes_every_existing_session_including_a_replayed_initiating_cookie()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory);
        using var initiatingClient = factory.CreateHttpsClient();
        using var otherClient = factory.CreateHttpsClient();

        var initiatingSignIn = await SignInAsync(initiatingClient, CurrentPassword);
        Assert.Equal(HttpStatusCode.OK, initiatingSignIn.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(otherClient, CurrentPassword)).StatusCode);
        var initiatingCookie = ReadAuthenticationCookie(initiatingSignIn);
        Assert.Equal(HttpStatusCode.NoContent, (await otherClient.GetAsync("/api/application/access")).StatusCode);

        Assert.Equal(
            HttpStatusCode.NoContent,
            (await ChangePasswordAsync(initiatingClient, CurrentPassword, NewPassword, NewPassword)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await otherClient.GetAsync("/api/application/access")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await initiatingClient.GetAsync("/api/auth/session")).StatusCode);

        using var replayClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false
        });
        using var replay = new HttpRequestMessage(HttpMethod.Get, "/api/auth/session");
        replay.Headers.Add("Cookie", initiatingCookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await replayClient.SendAsync(replay)).StatusCode);
    }

    [Theory]
    [InlineData(NewPassword, "DrugaLozinka7#", "PASSWORD_CONFIRMATION_MISMATCH", ConfirmationMismatchMessage)]
    [InlineData("slaba", "slaba", "PASSWORD_POLICY_VIOLATION", PolicyViolationMessage)]
    [InlineData("bezcifre!A", "bezcifre!A", "PASSWORD_POLICY_VIOLATION", PolicyViolationMessage)]
    public async Task Invalid_new_password_is_rejected_without_changes(
        string newPassword,
        string confirmation,
        string expectedCode,
        string expectedMessage)
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, CurrentPassword)).StatusCode);
        var stampBefore = (await FindUserAsync(factory)).SecurityStamp;

        var response = await ChangePasswordAsync(client, CurrentPassword, newPassword, confirmation);

        await AssertErrorAsync(response, expectedCode, expectedMessage);
        await AssertNothingWrittenAsync(factory, client, stampBefore, expectedFailedCount: 0);
    }

    [Theory]
    [InlineData("currentPassword")]
    [InlineData("newPassword")]
    [InlineData("confirmNewPassword")]
    public async Task Missing_field_is_rejected_without_changes(string missingField)
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, CurrentPassword)).StatusCode);
        var stampBefore = (await FindUserAsync(factory)).SecurityStamp;
        var body = new Dictionary<string, string>
        {
            ["currentPassword"] = CurrentPassword,
            ["newPassword"] = NewPassword,
            ["confirmNewPassword"] = NewPassword
        };
        body.Remove(missingField);

        var response = await PostWithTokenAsync(client, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertNothingWrittenAsync(factory, client, stampBefore, expectedFailedCount: 0);
    }

    [Fact]
    public async Task Wrong_current_password_is_rejected_and_counts_a_failed_attempt()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, CurrentPassword)).StatusCode);
        var user = await FindUserAsync(factory);

        var response = await ChangePasswordAsync(client, WrongPassword, NewPassword, NewPassword);

        await AssertErrorAsync(response, "CURRENT_PASSWORD_INCORRECT", CurrentPasswordIncorrectMessage);
        Assert.Contains(
            factory.LoggerProvider.Entries,
            entry => entry == $"Password change rejected for user {user.Id} with reason CurrentPasswordIncorrect");
        await AssertNothingWrittenAsync(factory, client, user.SecurityStamp, expectedFailedCount: 1);
    }

    [Fact]
    public async Task Confirmation_mismatch_is_reported_before_a_wrong_current_password_and_writes_nothing()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, CurrentPassword)).StatusCode);
        var stampBefore = (await FindUserAsync(factory)).SecurityStamp;

        var response = await ChangePasswordAsync(client, WrongPassword, NewPassword, "DrugaLozinka7#");

        await AssertErrorAsync(response, "PASSWORD_CONFIRMATION_MISMATCH", ConfirmationMismatchMessage);
        await AssertNothingWrittenAsync(factory, client, stampBefore, expectedFailedCount: 0);
    }

    [Fact]
    public async Task Wrong_current_password_is_reported_even_when_the_new_password_equals_the_real_current_one()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, CurrentPassword)).StatusCode);
        var stampBefore = (await FindUserAsync(factory)).SecurityStamp;

        var response = await ChangePasswordAsync(client, WrongPassword, CurrentPassword, CurrentPassword);

        await AssertErrorAsync(response, "CURRENT_PASSWORD_INCORRECT", CurrentPasswordIncorrectMessage);
        await AssertNothingWrittenAsync(factory, client, stampBefore, expectedFailedCount: 1);
    }

    [Fact]
    public async Task Wrong_current_password_equal_to_the_new_password_is_reported_as_incorrect()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, CurrentPassword)).StatusCode);
        var stampBefore = (await FindUserAsync(factory)).SecurityStamp;

        var response = await ChangePasswordAsync(client, WrongPassword, WrongPassword, WrongPassword);

        await AssertErrorAsync(response, "CURRENT_PASSWORD_INCORRECT", CurrentPasswordIncorrectMessage);
        await AssertNothingWrittenAsync(factory, client, stampBefore, expectedFailedCount: 1);
    }

    [Fact]
    public async Task Unchanged_password_is_rejected_after_verification_and_writes_nothing()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, CurrentPassword)).StatusCode);
        await AssertErrorAsync(
            await ChangePasswordAsync(client, WrongPassword, NewPassword, NewPassword),
            "CURRENT_PASSWORD_INCORRECT",
            CurrentPasswordIncorrectMessage);
        var stampBefore = (await FindUserAsync(factory)).SecurityStamp;

        var response = await ChangePasswordAsync(client, CurrentPassword, CurrentPassword, CurrentPassword);

        await AssertErrorAsync(response, "PASSWORD_UNCHANGED", PasswordUnchangedMessage);
        // The earlier failure stays counted: a verified but rejected change resets nothing.
        await AssertNothingWrittenAsync(factory, client, stampBefore, expectedFailedCount: 1);
    }

    [Fact]
    public async Task Fifth_failure_locks_the_change_and_sign_in_without_ending_the_session()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, CurrentPassword)).StatusCode);

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            await AssertErrorAsync(
                await ChangePasswordAsync(client, WrongPassword, NewPassword, NewPassword),
                "CURRENT_PASSWORD_INCORRECT",
                CurrentPasswordIncorrectMessage);
        }

        await AssertErrorAsync(
            await ChangePasswordAsync(client, WrongPassword, NewPassword, NewPassword),
            "PASSWORD_CHANGE_LOCKED",
            ChangeLockedMessage);

        var lockedUser = await FindUserAsync(factory);
        Assert.NotNull(lockedUser.LockoutEnd);
        Assert.Equal(0, lockedUser.AccessFailedCount);
        Assert.Contains(
            factory.LoggerProvider.Entries,
            entry => entry == $"Password change rejected for user {lockedUser.Id} with reason ChangeLocked");

        foreach (var submittedCurrentPassword in new[] { CurrentPassword, WrongPassword })
        {
            await AssertErrorAsync(
                await ChangePasswordAsync(client, submittedCurrentPassword, NewPassword, NewPassword),
                "PASSWORD_CHANGE_LOCKED",
                ChangeLockedMessage);
        }

        var stillLocked = await FindUserAsync(factory);
        Assert.Equal(0, stillLocked.AccessFailedCount);
        Assert.Equal(lockedUser.LockoutEnd, stillLocked.LockoutEnd);
        Assert.Equal(lockedUser.SecurityStamp, stillLocked.SecurityStamp);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/session")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync("/api/application/access")).StatusCode);

        using var otherClient = factory.CreateHttpsClient();
        var signIn = await SignInAsync(otherClient, CurrentPassword);
        Assert.Equal(HttpStatusCode.Unauthorized, signIn.StatusCode);
        var signInError = await signIn.Content.ReadFromJsonAsync<ApiErrorDto>();
        Assert.NotNull(signInError);
        Assert.Equal("SIGN_IN_FAILED", signInError.Code);
    }

    [Fact]
    public async Task Failed_sign_ins_and_failed_changes_share_one_lockout_counter()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, CurrentPassword)).StatusCode);

        using var otherClient = factory.CreateHttpsClient();
        for (var attempt = 1; attempt <= 4; attempt++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(otherClient, WrongPassword)).StatusCode);
        }

        await AssertErrorAsync(
            await ChangePasswordAsync(client, WrongPassword, NewPassword, NewPassword),
            "PASSWORD_CHANGE_LOCKED",
            ChangeLockedMessage);
        Assert.NotNull((await FindUserAsync(factory)).LockoutEnd);
    }

    [Fact]
    public async Task Successful_change_resets_the_failed_attempt_counter()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, CurrentPassword)).StatusCode);
        await ChangePasswordAsync(client, WrongPassword, NewPassword, NewPassword);
        await ChangePasswordAsync(client, WrongPassword, NewPassword, NewPassword);
        Assert.Equal(2, (await FindUserAsync(factory)).AccessFailedCount);

        var response = await ChangePasswordAsync(client, CurrentPassword, NewPassword, NewPassword);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(0, (await FindUserAsync(factory)).AccessFailedCount);
    }

    [Fact]
    public async Task Change_requires_antiforgery_token()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, CurrentPassword)).StatusCode);
        var stampBefore = (await FindUserAsync(factory)).SecurityStamp;

        var response = await client.PostAsJsonAsync(
            "/api/auth/password-change",
            new PasswordChangeRequestDto { CurrentPassword = CurrentPassword, NewPassword = NewPassword, ConfirmNewPassword = NewPassword });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertNothingWrittenAsync(factory, client, stampBefore, expectedFailedCount: 0);
    }

    [Fact]
    public async Task Anonymous_request_is_unauthorized()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = factory.CreateHttpsClient();

        var response = await ChangePasswordAsync(client, CurrentPassword, NewPassword, NewPassword);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }

    [Fact]
    public async Task Restricted_session_cannot_use_the_voluntary_change()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: true);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, CurrentPassword)).StatusCode);
        var stampBefore = (await FindUserAsync(factory)).SecurityStamp;

        var response = await ChangePasswordAsync(client, CurrentPassword, NewPassword, NewPassword);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var user = await FindUserAsync(factory);
        Assert.True(user.MustChangePassword);
        Assert.Equal(stampBefore, user.SecurityStamp);
        Assert.Equal(0, user.AccessFailedCount);
    }

    [Fact]
    public async Task User_deactivated_during_the_session_is_rejected_without_changes()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, CurrentPassword)).StatusCode);
        var stampBefore = (await FindUserAsync(factory)).SecurityStamp;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            // Written directly, so the security stamp stays unchanged and the session remains valid.
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var stored = await dbContext.Users.SingleAsync(user => user.UserName == "administrator");
            stored.IsActive = false;
            await dbContext.SaveChangesAsync();
        }

        var response = await ChangePasswordAsync(client, CurrentPassword, NewPassword, NewPassword);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByNameAsync("administrator");
            Assert.NotNull(user);
            Assert.Equal(stampBefore, user.SecurityStamp);
            Assert.Equal(0, user.AccessFailedCount);
            Assert.True(await userManager.CheckPasswordAsync(user, CurrentPassword));
            Assert.False(await userManager.CheckPasswordAsync(user, NewPassword));
        }
    }

    [Fact]
    public async Task User_required_to_change_password_during_the_request_is_forbidden_without_changes()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, CurrentPassword)).StatusCode);
        var stampBefore = (await FindUserAsync(factory)).SecurityStamp;

        // The stamp validator re-reads the claim on every request, so the flag is set only
        // after the request has passed authorization and before its transaction reads the user.
        await using var lockingConnection = new SqliteConnection(
            $"Data Source={factory.DatabasePath};Default Timeout=0;Pooling=False");
        await lockingConnection.OpenAsync();
        await ExecuteAsync(lockingConnection, "BEGIN IMMEDIATE;");
        factory.TransactionBarrier.Arm(participantCount: 1);

        var responseTask = ChangePasswordAsync(client, CurrentPassword, NewPassword, NewPassword);
        await WaitUntilAsync(() => factory.TransactionBarrier.Released);
        await ExecuteAsync(
            lockingConnection,
            "UPDATE AspNetUsers SET MustChangePassword = 1 WHERE UserName = 'administrator'; COMMIT;");
        var response = await responseTask;

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByNameAsync("administrator");
        Assert.NotNull(user);
        Assert.True(user.MustChangePassword);
        Assert.Equal(stampBefore, user.SecurityStamp);
        Assert.Equal(0, user.AccessFailedCount);
        Assert.Null(user.LockoutEnd);
        Assert.True(await userManager.CheckPasswordAsync(user, CurrentPassword));
        Assert.False(await userManager.CheckPasswordAsync(user, NewPassword));
    }

    [Fact]
    public async Task Concurrent_changes_of_the_same_user_succeed_once_and_reject_the_revoked_session()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory);
        using var firstClient = factory.CreateHttpsClient();
        using var secondClient = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(firstClient, CurrentPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(secondClient, CurrentPassword)).StatusCode);

        // Both requests pass the pre-transaction checks before either transaction begins.
        factory.TransactionBarrier.Arm(participantCount: 2);
        var responses = await Task.WhenAll(
            ChangePasswordAsync(firstClient, CurrentPassword, NewPassword, NewPassword),
            ChangePasswordAsync(secondClient, CurrentPassword, NewPassword, NewPassword));

        Assert.True(factory.TransactionBarrier.Released);
        Assert.Equal(
            new[] { HttpStatusCode.NoContent, HttpStatusCode.Unauthorized },
            responses.Select(response => response.StatusCode).Order().ToArray());

        Assert.Single(
            factory.LoggerProvider.Entries,
            entry => entry.Contains("changed the password", StringComparison.Ordinal));
        Assert.Contains(
            factory.LoggerProvider.Entries,
            entry => entry.EndsWith("with reason SessionNotRecognized", StringComparison.Ordinal));
        Assert.Equal(0, (await FindUserAsync(factory)).AccessFailedCount);
        using var verificationClient = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(verificationClient, CurrentPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(verificationClient, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task Logs_record_outcomes_without_submitted_passwords()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, CurrentPassword)).StatusCode);

        await ChangePasswordAsync(client, WrongPassword, "Odbijena5$", "Odbijena5$");
        await ChangePasswordAsync(client, CurrentPassword, "Odbijena5$", "Odbijena6$");
        await ChangePasswordAsync(client, CurrentPassword, NewPassword, NewPassword);

        var logs = string.Join(Environment.NewLine, factory.LoggerProvider.Entries);
        Assert.Contains("changed the password", logs, StringComparison.Ordinal);
        Assert.Contains("with reason CurrentPasswordIncorrect", logs, StringComparison.Ordinal);
        Assert.Contains("with reason ConfirmationMismatch", logs, StringComparison.Ordinal);
        Assert.DoesNotContain(CurrentPassword, logs, StringComparison.Ordinal);
        Assert.DoesNotContain(WrongPassword, logs, StringComparison.Ordinal);
        Assert.DoesNotContain("Odbijena5$", logs, StringComparison.Ordinal);
        Assert.DoesNotContain("Odbijena6$", logs, StringComparison.Ordinal);
        Assert.DoesNotContain(NewPassword, logs, StringComparison.Ordinal);
    }

    private static async Task AssertErrorAsync(
        HttpResponseMessage response,
        string expectedCode,
        string expectedMessage)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ApiErrorDto>();
        Assert.NotNull(error);
        Assert.Equal(expectedCode, error.Code);
        Assert.Equal(expectedMessage, error.Message);
    }

    private static async Task AssertNothingWrittenAsync(
        AuthenticationWebApplicationFactory factory,
        HttpClient client,
        string? stampBefore,
        int expectedFailedCount)
    {
        var user = await FindUserAsync(factory);
        Assert.Equal(stampBefore, user.SecurityStamp);
        Assert.Equal(expectedFailedCount, user.AccessFailedCount);
        Assert.Null(user.LockoutEnd);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/session")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync("/api/application/access")).StatusCode);

        // Signing in resets the failure counter, so it runs after the counter was read.
        using var otherClient = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(otherClient, CurrentPassword)).StatusCode);
    }

    private static async Task ExecuteAsync(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!condition())
        {
            await Task.Delay(10, timeout.Token);
        }
    }

    private static async Task<AuthenticationWebApplicationFactory> CreateFactoryAsync()
    {
        var factory = new AuthenticationWebApplicationFactory();
        await factory.InitializeDatabaseAsync();
        return factory;
    }

    private static async Task CreateUserAsync(
        AuthenticationWebApplicationFactory factory,
        bool requiresPasswordChange = false)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roleManager.RoleExistsAsync(UserRoles.Administrator))
        {
            Assert.True((await roleManager.CreateAsync(new IdentityRole(UserRoles.Administrator))).Succeeded);
        }

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = "administrator",
            FirstName = "Petar",
            LastName = "Petrović",
            MustChangePassword = requiresPasswordChange
        };
        Assert.True((await userManager.CreateAsync(user, CurrentPassword)).Succeeded);
        Assert.True((await userManager.AddToRoleAsync(user, UserRoles.Administrator)).Succeeded);
    }

    private static async Task<ApplicationUser> FindUserAsync(AuthenticationWebApplicationFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByNameAsync("administrator");
        Assert.NotNull(user);
        return user;
    }

    private static async Task<HttpResponseMessage> SignInAsync(HttpClient client, string password)
    {
        var token = await client.GetFromJsonAsync<AntiforgeryTokenDto>("/api/auth/antiforgery");
        Assert.NotNull(token);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-in")
        {
            Content = JsonContent.Create(new SignInRequestDto { Username = "administrator", Password = password })
        };
        request.Headers.Add("X-CSRF-TOKEN", token.RequestToken);
        return await client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> ChangePasswordAsync(
        HttpClient client,
        string currentPassword,
        string newPassword,
        string confirmation) =>
        PostWithTokenAsync(
            client,
            new PasswordChangeRequestDto { CurrentPassword = currentPassword, NewPassword = newPassword, ConfirmNewPassword = confirmation });

    private static async Task<HttpResponseMessage> PostWithTokenAsync(HttpClient client, object body)
    {
        var token = await client.GetFromJsonAsync<AntiforgeryTokenDto>("/api/auth/antiforgery");
        Assert.NotNull(token);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/password-change")
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Add("X-CSRF-TOKEN", token.RequestToken);
        return await client.SendAsync(request);
    }

    private static string ReadAuthenticationCookie(HttpResponseMessage response)
    {
        var setCookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), value =>
            value.StartsWith($"{AuthenticationCookieName}=", StringComparison.Ordinal));
        return setCookie.Split(';', 2)[0];
    }
}
