using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Controllers;

public sealed class SignOutTests
{
    private const string Password = "Privremena1!";
    private const string AuthenticationCookieName = "__Host-TransportManager.Auth";

    [Theory]
    [InlineData(false, "/api/application/access")]
    [InlineData(true, "/api/auth/session")]
    public async Task Sign_out_ends_the_session_and_a_replayed_cookie_is_rejected(
        bool requiresPasswordChange,
        string protectedPath)
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange);
        using var client = factory.CreateHttpsClient();
        var signIn = await SignInAsync(client);
        Assert.Equal(HttpStatusCode.OK, signIn.StatusCode);
        var session = await signIn.Content.ReadFromJsonAsync<CurrentSessionDto>();
        Assert.NotNull(session);
        Assert.Equal(requiresPasswordChange, session.RequiresPasswordChange);
        var preSignOutCookie = ReadAuthenticationCookie(signIn);
        Assert.Equal(
            HttpStatusCode.OK,
            (await SendWithCookieAsync(factory, "/api/auth/session", preSignOutCookie)).StatusCode);

        var response = await SignOutAsync(client);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var clearedCookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), value =>
            value.StartsWith($"{AuthenticationCookieName}=", StringComparison.Ordinal));
        Assert.Contains("expires=Thu, 01 Jan 1970", clearedCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/session")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/application/access")).StatusCode);

        var replay = await SendWithCookieAsync(factory, protectedPath, preSignOutCookie);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
    }

    [Fact]
    public async Task Sign_out_also_ends_other_sessions_of_the_same_user()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: false);
        using var signingOutClient = factory.CreateHttpsClient();
        using var otherClient = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(signingOutClient)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(otherClient)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await otherClient.GetAsync("/api/application/access")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await SignOutAsync(signingOutClient)).StatusCode);

        // Intended consequence of rotating the security stamp: every device is signed out.
        Assert.Equal(HttpStatusCode.Unauthorized, (await otherClient.GetAsync("/api/application/access")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await otherClient.GetAsync("/api/auth/session")).StatusCode);
    }

    [Fact]
    public async Task Same_client_can_sign_in_again_after_sign_out_with_a_fresh_token()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: false);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SignOutAsync(client)).StatusCode);

        var secondSignIn = await SignInAsync(client);

        Assert.Equal(HttpStatusCode.OK, secondSignIn.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync("/api/application/access")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SignOutAsync(client)).StatusCode);
    }

    [Fact]
    public async Task Revoked_session_with_a_previously_valid_token_is_unauthorized_not_bad_request()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: false);
        using var revokedClient = factory.CreateHttpsClient();
        using var signingOutClient = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(revokedClient)).StatusCode);
        var tokenBeforeRevocation = await GetTokenAsync(revokedClient);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(signingOutClient)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SignOutAsync(signingOutClient)).StatusCode);

        // The revoked client still holds its authentication and antiforgery cookies and
        // sends the request token that was issued to it before revocation.
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-out");
        request.Headers.Add("X-CSRF-TOKEN", tokenBeforeRevocation);
        var response = await revokedClient.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }

    [Fact]
    public async Task Anonymous_request_with_a_valid_token_is_unauthorized()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = factory.CreateHttpsClient();

        var response = await SignOutAsync(client);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("invalid-request-token")]
    public async Task Missing_or_invalid_token_is_rejected_without_ending_the_session(string? requestToken)
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: false);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client)).StatusCode);
        var stampBefore = (await FindUserAsync(factory)).SecurityStamp;

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-out");
        if (requestToken is not null)
        {
            request.Headers.Add("X-CSRF-TOKEN", requestToken);
        }
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(response.Headers.TryGetValues("Set-Cookie", out var cookies)
            && cookies.Any(value => value.StartsWith($"{AuthenticationCookieName}=", StringComparison.Ordinal)));
        Assert.Equal(stampBefore, (await FindUserAsync(factory)).SecurityStamp);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/session")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync("/api/application/access")).StatusCode);
    }

    [Fact]
    public async Task Persistent_database_contention_fails_without_signing_out()
    {
        await using var factory = new AuthenticationWebApplicationFactory(busyTimeoutSeconds: 1);
        await factory.InitializeDatabaseAsync();
        await CreateUserAsync(factory, requiresPasswordChange: false);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client)).StatusCode);
        var token = await GetTokenAsync(client);
        var stampBefore = (await FindUserAsync(factory)).SecurityStamp;

        HttpResponseMessage response;
        await using (var lockingConnection = await AcquireWriteLockAsync(factory.DatabasePath))
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-out");
            request.Headers.Add("X-CSRF-TOKEN", token);
            response = await client.SendAsync(request);
            await ExecuteAsync(lockingConnection, "ROLLBACK;");
        }

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.False(response.Headers.TryGetValues("Set-Cookie", out var cookies)
            && cookies.Any(value => value.StartsWith($"{AuthenticationCookieName}=", StringComparison.Ordinal)));
        Assert.Equal(stampBefore, (await FindUserAsync(factory)).SecurityStamp);
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync("/api/application/access")).StatusCode);

        var logs = string.Join(Environment.NewLine, factory.LoggerProvider.Entries);
        Assert.Contains("SignOutStampRotation exhausted its retry budget", logs, StringComparison.Ordinal);
        Assert.DoesNotContain("signed out", logs, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sign_out_is_logged_without_credentials()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: false);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await SignOutAsync(client)).StatusCode);

        var logs = string.Join(Environment.NewLine, factory.LoggerProvider.Entries);
        Assert.Contains("signed out", logs, StringComparison.Ordinal);
        Assert.DoesNotContain(Password, logs, StringComparison.Ordinal);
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
        Assert.True((await userManager.CreateAsync(user, Password)).Succeeded);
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

    private static async Task<HttpResponseMessage> SignInAsync(HttpClient client)
    {
        var token = await GetTokenAsync(client);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-in")
        {
            Content = JsonContent.Create(new SignInRequestDto { Username = "administrator", Password = Password })
        };
        request.Headers.Add("X-CSRF-TOKEN", token);
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> SignOutAsync(HttpClient client)
    {
        var token = await GetTokenAsync(client);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-out");
        request.Headers.Add("X-CSRF-TOKEN", token);
        return await client.SendAsync(request);
    }

    private static async Task<string> GetTokenAsync(HttpClient client)
    {
        var token = await client.GetFromJsonAsync<AntiforgeryTokenDto>("/api/auth/antiforgery");
        Assert.NotNull(token);
        return token.RequestToken;
    }

    private static async Task<HttpResponseMessage> SendWithCookieAsync(
        AuthenticationWebApplicationFactory factory,
        string path,
        string cookie)
    {
        using var client = CreateClientWithoutCookies(factory);
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Cookie", cookie);
        return await client.SendAsync(request);
    }

    private static HttpClient CreateClientWithoutCookies(AuthenticationWebApplicationFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false
        });

    private static string ReadAuthenticationCookie(HttpResponseMessage response)
    {
        var setCookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), value =>
            value.StartsWith($"{AuthenticationCookieName}=", StringComparison.Ordinal));
        return setCookie.Split(';', 2)[0];
    }

    private static async Task<SqliteConnection> AcquireWriteLockAsync(string databasePath)
    {
        var connection = new SqliteConnection(
            $"Data Source={databasePath};Default Timeout=0;Pooling=False");
        await connection.OpenAsync();
        await ExecuteAsync(connection, "BEGIN IMMEDIATE;");
        return connection;
    }

    private static async Task ExecuteAsync(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }
}
