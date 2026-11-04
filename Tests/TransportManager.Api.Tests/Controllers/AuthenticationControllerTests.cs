using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Controllers;

public sealed class AuthenticationControllerTests
{
    private const string ValidPassword = "Privremena1!";
    private const string FailureMessage =
        "Prijava nije uspela. Proverite korisničko ime i lozinku.";

    [Theory]
    [InlineData(true, HttpStatusCode.Forbidden)]
    [InlineData(false, HttpStatusCode.NoContent)]
    public async Task Sign_in_establishes_restricted_or_normal_session(
        bool requiresPasswordChange,
        HttpStatusCode expectedPrivateAccessStatus)
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: requiresPasswordChange);
        using var client = factory.CreateHttpsClient();

        var response = await SignInAsync(client, "administrator", ValidPassword);

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            await response.Content.ReadAsStringAsync());
        var session = await response.Content.ReadFromJsonAsync<CurrentSessionDto>();
        Assert.NotNull(session);
        Assert.Equal("administrator", session.Username);
        Assert.Equal("Petar", session.FirstName);
        Assert.Equal("Petrović", session.LastName);
        Assert.Equal(UserRoles.Administrator, session.Role);
        Assert.Equal(requiresPasswordChange, session.RequiresPasswordChange);

        var currentSessionResponse = await client.GetAsync("/api/auth/session");
        Assert.Equal(HttpStatusCode.OK, currentSessionResponse.StatusCode);
        Assert.Equal(expectedPrivateAccessStatus, (await client.GetAsync("/api/application/access")).StatusCode);
    }

    [Fact]
    public async Task Current_session_returns_only_the_approved_shape()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: false);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, "administrator", ValidPassword)).StatusCode);

        var response = await client.GetAsync("/api/auth/session");
        var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var properties = document.RootElement.EnumerateObject().Select(property => property.Name).ToArray();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            [
                "username",
                "firstName",
                "lastName",
                "role",
                "requiresPasswordChange",
                "idleExpiresInSeconds",
                "absoluteExpiresInSeconds",
                "warningLeadSeconds"
            ],
            properties);
    }

    [Fact]
    public async Task Unauthenticated_api_requests_return_status_codes_without_html_redirects()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = factory.CreateHttpsClient();

        var sessionResponse = await client.GetAsync("/api/auth/session");
        var privateResponse = await client.GetAsync("/api/application/access");

        Assert.Equal(HttpStatusCode.Unauthorized, sessionResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, privateResponse.StatusCode);
        Assert.Null(sessionResponse.Headers.Location);
        Assert.Null(privateResponse.Headers.Location);
    }

    [Fact]
    public async Task OpenApi_document_is_available_only_in_development()
    {
        await using var developmentFactory = await CreateFactoryAsync();
        using var developmentClient = developmentFactory.CreateHttpsClient();
        Assert.Equal(
            HttpStatusCode.OK,
            (await developmentClient.GetAsync("/openapi/v1.json")).StatusCode);

        await using var productionFactory = await CreateFactoryAsync("Production");
        using var productionClient = productionFactory.CreateHttpsClient();
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await productionClient.GetAsync("/openapi/v1.json")).StatusCode);
    }

    [Fact]
    public async Task Sign_in_requires_antiforgery_token()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: false);
        using var client = factory.CreateHttpsClient();

        var response = await client.PostAsJsonAsync(
            "/api/auth/sign-in",
            new SignInRequestDto { Username = "administrator", Password = ValidPassword });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Successful_sign_in_issues_secure_nonpersistent_strict_cookie()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: false);
        using var client = factory.CreateHttpsClient();

        var response = await SignInAsync(client, "administrator", ValidPassword);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), value =>
            value.StartsWith("__Host-TransportManager.Auth=", StringComparison.Ordinal));

        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("expires=", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("max-age=", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Ticket_expires_after_thirty_minutes_without_sliding_renewal()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: false);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, "administrator", ValidPassword)).StatusCode);

        factory.TimeProvider.Advance(TimeSpan.FromMinutes(20));
        var intermediateResponse = await client.GetAsync("/api/auth/session");
        Assert.Equal(HttpStatusCode.OK, intermediateResponse.StatusCode);
        Assert.DoesNotContain(
            intermediateResponse.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            value => value.StartsWith("__Host-TransportManager.Auth=", StringComparison.Ordinal));

        factory.TimeProvider.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await client.GetAsync("/api/auth/session")).StatusCode);
    }

    [Fact]
    public async Task Successful_sign_in_resets_failure_counter()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: false);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(client, "administrator", "Pogresna1!")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, "administrator", ValidPassword)).StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByNameAsync("administrator");
        Assert.NotNull(user);
        Assert.Equal(0, user.AccessFailedCount);
    }

    [Fact]
    public async Task Fifth_failure_locks_account_for_fifteen_minutes_and_blocks_valid_password()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: false);
        using var client = factory.CreateHttpsClient();

        var beforeFailures = DateTimeOffset.UtcNow;
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            Assert.Equal(
                HttpStatusCode.Unauthorized,
                (await SignInAsync(client, "administrator", "Pogresna1!")).StatusCode);
        }

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await SignInAsync(client, "administrator", ValidPassword)).StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByNameAsync("administrator");
        Assert.NotNull(user);
        Assert.NotNull(user.LockoutEnd);
        Assert.InRange(
            user.LockoutEnd.Value,
            beforeFailures.AddMinutes(15),
            DateTimeOffset.UtcNow.AddMinutes(15));
    }

    [Fact]
    public async Task All_external_failures_are_identical_and_logs_contain_no_submitted_credentials()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: false);
        await CreateUserAsync(factory, "inactive", requiresPasswordChange: false, isActive: false);
        using var client = factory.CreateHttpsClient();

        var invalidPassword = await ReadFailureAsync(client, "administrator", "SecretAttempt9!");
        var nonexistent = await ReadFailureAsync(client, "missing-sensitive-name", "SecretAttempt9!");
        var inactive = await ReadFailureAsync(client, "inactive", ValidPassword);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByNameAsync("administrator");
            Assert.NotNull(user);
            await userManager.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddMinutes(15));
        }

        var locked = await ReadFailureAsync(client, "administrator", ValidPassword);

        Assert.All([invalidPassword, nonexistent, inactive, locked], failure =>
        {
            Assert.Equal(HttpStatusCode.Unauthorized, failure.StatusCode);
            Assert.Equal("SIGN_IN_FAILED", failure.Error.Code);
            Assert.Equal(FailureMessage, failure.Error.Message);
            Assert.False(failure.HasAuthenticationCookie);
        });

        var logs = string.Join(Environment.NewLine, factory.LoggerProvider.Entries);
        Assert.DoesNotContain("SecretAttempt9!", logs, StringComparison.Ordinal);
        Assert.DoesNotContain("missing-sensitive-name", logs, StringComparison.Ordinal);
        Assert.DoesNotContain("Petar", logs, StringComparison.Ordinal);
        Assert.DoesNotContain("Petrović", logs, StringComparison.Ordinal);
    }

    private static async Task<AuthenticationWebApplicationFactory> CreateFactoryAsync(
        string environment = "Development")
    {
        var factory = new AuthenticationWebApplicationFactory(environment);
        await factory.InitializeDatabaseAsync();
        return factory;
    }

    private static async Task CreateUserAsync(
        AuthenticationWebApplicationFactory factory,
        string username = "administrator",
        bool requiresPasswordChange = true,
        bool isActive = true)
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
            UserName = username,
            FirstName = "Petar",
            LastName = "Petrović",
            IsActive = isActive,
            MustChangePassword = requiresPasswordChange
        };
        Assert.True((await userManager.CreateAsync(user, ValidPassword)).Succeeded);
        Assert.True((await userManager.AddToRoleAsync(user, UserRoles.Administrator)).Succeeded);
    }

    private static async Task<HttpResponseMessage> SignInAsync(
        HttpClient client,
        string username,
        string password)
    {
        var token = await client.GetFromJsonAsync<AntiforgeryTokenDto>("/api/auth/antiforgery");
        Assert.NotNull(token);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-in")
        {
            Content = JsonContent.Create(new SignInRequestDto { Username = username, Password = password })
        };
        request.Headers.Add("X-CSRF-TOKEN", token.RequestToken);
        return await client.SendAsync(request);
    }

    private static async Task<FailureResponse> ReadFailureAsync(
        HttpClient client,
        string username,
        string password)
    {
        var response = await SignInAsync(client, username, password);
        var error = await response.Content.ReadFromJsonAsync<ApiErrorDto>();
        Assert.NotNull(error);
        return new FailureResponse(
            response.StatusCode,
            error,
            response.Headers.TryGetValues("Set-Cookie", out var cookies)
            && cookies.Any(value => value.StartsWith(
                "__Host-TransportManager.Auth=",
                StringComparison.Ordinal)));
    }

    private sealed record FailureResponse(
        HttpStatusCode StatusCode,
        ApiErrorDto Error,
        bool HasAuthenticationCookie);
}
