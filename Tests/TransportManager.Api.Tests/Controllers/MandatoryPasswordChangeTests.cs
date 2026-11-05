using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Controllers;

public sealed class MandatoryPasswordChangeTests
{
    private const string TemporaryPassword = "Privremena1!";
    private const string NewPassword = "NovaLozinka7#";
    private const string AuthenticationCookieName = "__Host-TransportManager.Auth";

    [Fact]
    public async Task Successful_change_lifts_restriction_and_requires_new_sign_in_with_new_password()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: true);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, TemporaryPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/application/access")).StatusCode);

        var response = await ChangePasswordAsync(client, NewPassword, NewPassword);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var clearedCookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), value =>
            value.StartsWith($"{AuthenticationCookieName}=", StringComparison.Ordinal));
        Assert.Contains("expires=Thu, 01 Jan 1970", clearedCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/session")).StatusCode);

        var user = await FindUserAsync(factory);
        Assert.False(user.MustChangePassword);

        Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(client, TemporaryPassword)).StatusCode);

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
        await CreateUserAsync(factory, requiresPasswordChange: true);
        using var initiatingClient = factory.CreateHttpsClient();
        using var otherClient = factory.CreateHttpsClient();

        var initiatingSignIn = await SignInAsync(initiatingClient, TemporaryPassword);
        Assert.Equal(HttpStatusCode.OK, initiatingSignIn.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(otherClient, TemporaryPassword)).StatusCode);
        var initiatingCookie = ReadAuthenticationCookie(initiatingSignIn);
        Assert.Equal(HttpStatusCode.OK, (await otherClient.GetAsync("/api/auth/session")).StatusCode);

        Assert.Equal(
            HttpStatusCode.NoContent,
            (await ChangePasswordAsync(initiatingClient, NewPassword, NewPassword)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await otherClient.GetAsync("/api/auth/session")).StatusCode);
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

    [Fact]
    public async Task Concurrent_changes_of_the_same_user_succeed_once_and_forbid_the_other()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: true);
        using var firstClient = factory.CreateHttpsClient();
        using var secondClient = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(firstClient, TemporaryPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(secondClient, TemporaryPassword)).StatusCode);

        // Both requests pass the pre-transaction checks before either transaction begins.
        factory.TransactionBarrier.Arm(participantCount: 2);
        var responses = await Task.WhenAll(
            ChangePasswordAsync(firstClient, NewPassword, NewPassword),
            ChangePasswordAsync(secondClient, NewPassword, NewPassword));

        Assert.True(factory.TransactionBarrier.Released);
        Assert.Equal(
            new[] { HttpStatusCode.NoContent, HttpStatusCode.Forbidden },
            responses.Select(response => response.StatusCode).Order().ToArray());

        Assert.False((await FindUserAsync(factory)).MustChangePassword);
        Assert.Single(
            factory.LoggerProvider.Entries,
            entry => entry.Contains("replaced the temporary password", StringComparison.Ordinal));
        using var verificationClient = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(verificationClient, TemporaryPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(verificationClient, NewPassword)).StatusCode);
    }

    [Theory]
    [InlineData(NewPassword, "DrugaLozinka7#", "PASSWORD_CONFIRMATION_MISMATCH", "Nova lozinka i potvrda lozinke se ne podudaraju.")]
    [InlineData("slaba", "slaba", "PASSWORD_POLICY_VIOLATION", "Lozinka mora imati najmanje 8 karaktera, najmanje jedno veliko slovo, jedno malo slovo, jednu cifru i jedan specijalni karakter.")]
    [InlineData("bezcifre!A", "bezcifre!A", "PASSWORD_POLICY_VIOLATION", "Lozinka mora imati najmanje 8 karaktera, najmanje jedno veliko slovo, jedno malo slovo, jednu cifru i jedan specijalni karakter.")]
    [InlineData(TemporaryPassword, TemporaryPassword, "PASSWORD_REUSED", "Nova lozinka mora biti različita od privremene lozinke.")]
    public async Task Rejected_change_returns_error_and_leaves_password_and_restriction_unchanged(
        string newPassword,
        string confirmation,
        string expectedCode,
        string expectedMessage)
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: true);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, TemporaryPassword)).StatusCode);
        var stampBefore = (await FindUserAsync(factory)).SecurityStamp;

        var response = await ChangePasswordAsync(client, newPassword, confirmation);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ApiErrorDto>();
        Assert.NotNull(error);
        Assert.Equal(expectedCode, error.Code);
        Assert.Equal(expectedMessage, error.Message);
        await AssertUnchangedAsync(factory, client, stampBefore);
    }

    [Fact]
    public async Task Missing_fields_are_rejected_without_changes()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: true);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, TemporaryPassword)).StatusCode);
        var stampBefore = (await FindUserAsync(factory)).SecurityStamp;

        var response = await PostWithTokenAsync(client, new { newPassword = NewPassword });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertUnchangedAsync(factory, client, stampBefore);
    }

    [Fact]
    public async Task Change_requires_antiforgery_token()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: true);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, TemporaryPassword)).StatusCode);
        var stampBefore = (await FindUserAsync(factory)).SecurityStamp;

        var response = await client.PostAsJsonAsync(
            "/api/auth/mandatory-password-change",
            new MandatoryPasswordChangeRequestDto { NewPassword = NewPassword, ConfirmNewPassword = NewPassword });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertUnchangedAsync(factory, client, stampBefore);
    }

    [Fact]
    public async Task Anonymous_request_is_unauthorized()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = factory.CreateHttpsClient();

        var response = await ChangePasswordAsync(client, NewPassword, NewPassword);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }

    [Fact]
    public async Task Normal_session_cannot_use_the_mandatory_change()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: false);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, TemporaryPassword)).StatusCode);

        var response = await ChangePasswordAsync(client, NewPassword, NewPassword);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, TemporaryPassword)).StatusCode);
    }

    [Fact]
    public async Task Logs_do_not_contain_submitted_passwords()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: true);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, TemporaryPassword)).StatusCode);

        await ChangePasswordAsync(client, "Odbijena5$", "Odbijena6$");
        await ChangePasswordAsync(client, NewPassword, NewPassword);

        var logs = string.Join(Environment.NewLine, factory.LoggerProvider.Entries);
        Assert.Contains("replaced the temporary password", logs, StringComparison.Ordinal);
        Assert.DoesNotContain("Odbijena5$", logs, StringComparison.Ordinal);
        Assert.DoesNotContain("Odbijena6$", logs, StringComparison.Ordinal);
        Assert.DoesNotContain(NewPassword, logs, StringComparison.Ordinal);
        Assert.DoesNotContain(TemporaryPassword, logs, StringComparison.Ordinal);
    }

    private static async Task AssertUnchangedAsync(
        AuthenticationWebApplicationFactory factory,
        HttpClient client,
        string? stampBefore)
    {
        var user = await FindUserAsync(factory);
        Assert.True(user.MustChangePassword);
        Assert.Equal(stampBefore, user.SecurityStamp);

        var session = await client.GetFromJsonAsync<CurrentSessionDto>("/api/auth/session");
        Assert.NotNull(session);
        Assert.True(session.RequiresPasswordChange);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/application/access")).StatusCode);

        using var otherClient = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(otherClient, TemporaryPassword)).StatusCode);
    }

    private static async Task<AuthenticationWebApplicationFactory> CreateFactoryAsync()
    {
        var factory = new AuthenticationWebApplicationFactory();
        await factory.InitializeDatabaseAsync();
        return factory;
    }

    private static async Task CreateUserAsync(
        AuthenticationWebApplicationFactory factory,
        bool requiresPasswordChange)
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
        Assert.True((await userManager.CreateAsync(user, TemporaryPassword)).Succeeded);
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
        string newPassword,
        string confirmation) =>
        PostWithTokenAsync(client, new MandatoryPasswordChangeRequestDto { NewPassword = newPassword, ConfirmNewPassword = confirmation });

    private static async Task<HttpResponseMessage> PostWithTokenAsync(HttpClient client, object body)
    {
        var token = await client.GetFromJsonAsync<AntiforgeryTokenDto>("/api/auth/antiforgery");
        Assert.NotNull(token);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/mandatory-password-change")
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
