using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using TransportManager.Api.Controllers.ExceptionHandling;
using TransportManager.Api.Domain;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Controllers;

public sealed class ApiExceptionHandlingTests
{
    private const string Password = "Privremena1!";
    private const string InternalDetailMarker = "internal-detail-marker";

    [Fact]
    public async Task Unexpected_exception_in_an_authentication_endpoint_returns_the_safe_500_logged_once()
    {
        await using var factory = new AuthenticationWebApplicationFactory();
        await factory.InitializeDatabaseAsync();
        using var throwingFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IAuthenticationService>();
                services.AddScoped<IAuthenticationService, ThrowingAuthenticationService>();
            }));
        using var client = CreateHttpsClient(throwingFactory);
        var errorsBefore = CountErrors(factory);

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-in")
        {
            Content = JsonContent.Create(new SignInRequestDto { Username = "administrator", Password = Password })
        };
        request.Headers.Add("X-CSRF-TOKEN", await GetTokenAsync(client));
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        AssertUnexpectedErrorBody(body);
        Assert.DoesNotContain(InternalDetailMarker, body, StringComparison.Ordinal);
        Assert.DoesNotContain(nameof(InvalidOperationException), body, StringComparison.Ordinal);
        Assert.DoesNotContain(nameof(ThrowingAuthenticationService), body, StringComparison.Ordinal);
        AssertApiNoStore(response);
        // The framework's own cache-header callback also adds Expires: -1; it is harmless next
        // to no-store and is pinned here so that any other header change is noticed.
        Assert.Equal(["-1"], response.Content.Headers.GetValues("Expires"));

        Assert.Equal(errorsBefore + 1, CountErrors(factory));
        var error = factory.LoggerProvider.Records.Last(record => record.Level >= LogLevel.Error);
        Assert.Equal(LogLevel.Error, error.Level);
        Assert.Equal(typeof(ApiExceptionHandler).FullName, error.Category);
        Assert.Contains(InternalDetailMarker, error.Exception?.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Exhausted_busy_retries_in_the_password_change_still_return_500_with_the_safe_body()
    {
        await using var factory = new AuthenticationWebApplicationFactory(busyTimeoutSeconds: 1);
        await factory.InitializeDatabaseAsync();
        await CreateUserAsync(factory);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client)).StatusCode);
        var token = await GetTokenAsync(client);

        HttpResponseMessage response;
        await using (var lockingConnection = await AcquireWriteLockAsync(factory.DatabasePath))
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/password-change")
            {
                Content = JsonContent.Create(
                    new PasswordChangeRequestDto { CurrentPassword = Password, NewPassword = "NovaLozinka2!", ConfirmNewPassword = "NovaLozinka2!" })
            };
            request.Headers.Add("X-CSRF-TOKEN", token);
            response = await client.SendAsync(request);
            await ExecuteAsync(lockingConnection, "ROLLBACK;");
        }

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        AssertUnexpectedErrorBody(body);
        Assert.DoesNotContain("locked", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SQLite", body, StringComparison.OrdinalIgnoreCase);
        AssertApiNoStore(response);

        var handlerError = Assert.Single(
            factory.LoggerProvider.Records,
            record => record.Category == typeof(ApiExceptionHandler).FullName);
        Assert.Equal(LogLevel.Error, handlerError.Level);
        Assert.IsType<SqliteException>(handlerError.Exception, exactMatch: false);
    }

    [Fact]
    public async Task Automatic_validation_errors_use_the_camel_case_json_request_names()
    {
        await using var factory = new AuthenticationWebApplicationFactory();
        await factory.InitializeDatabaseAsync();
        using var client = factory.CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-in")
        {
            Content = JsonContent.Create(new { })
        };
        request.Headers.Add("X-CSRF-TOKEN", await GetTokenAsync(client));

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var keys = problem.RootElement
            .GetProperty("errors")
            .EnumerateObject()
            .Select(property => property.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(["password", "username"], keys);
    }

    private static void AssertUnexpectedErrorBody(string body)
    {
        var error = JsonSerializer.Deserialize<Dictionary<string, string>>(body);
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["code"] = "UNEXPECTED_ERROR",
                ["message"] = "Došlo je do neočekivane greške na serveru."
            },
            error);
    }

    private static void AssertApiNoStore(HttpResponseMessage response)
    {
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("no-cache", Assert.Single(response.Headers.Pragma).Name);
    }

    private static int CountErrors(AuthenticationWebApplicationFactory factory) =>
        factory.LoggerProvider.Records.Count(record => record.Level >= LogLevel.Error);

    private static HttpClient CreateHttpsClient(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true
        });

    private static async Task CreateUserAsync(AuthenticationWebApplicationFactory factory)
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
            IsActive = true,
            MustChangePassword = false
        };
        Assert.True((await userManager.CreateAsync(user, Password)).Succeeded);
        Assert.True((await userManager.AddToRoleAsync(user, UserRoles.Administrator)).Succeeded);
    }

    private static async Task<HttpResponseMessage> SignInAsync(HttpClient client)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-in")
        {
            Content = JsonContent.Create(new SignInRequestDto { Username = "administrator", Password = Password })
        };
        request.Headers.Add("X-CSRF-TOKEN", await GetTokenAsync(client));
        return await client.SendAsync(request);
    }

    private static async Task<string> GetTokenAsync(HttpClient client)
    {
        var token = await client.GetFromJsonAsync<AntiforgeryTokenDto>("/api/auth/antiforgery");
        Assert.NotNull(token);
        return token.RequestToken;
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

    private sealed class ThrowingAuthenticationService : IAuthenticationService
    {
        private static InvalidOperationException Failure() =>
            new($"{InternalDetailMarker}: simulated failure inside the authentication service");

        public Task<AuthenticationResult> SignInAsync(
            SignInRequestDto request,
            CancellationToken cancellationToken = default) => throw Failure();

        public Task<CurrentSessionDto?> GetCurrentSessionAsync(
            ClaimsPrincipal principal,
            CancellationToken cancellationToken = default) => throw Failure();

        public Task<SessionLifetimeDto?> RenewSessionAsync(
            ClaimsPrincipal principal,
            CancellationToken cancellationToken = default) => throw Failure();

        public Task<MandatoryPasswordChangeResult> ReplaceTemporaryPasswordAsync(
            ClaimsPrincipal principal,
            MandatoryPasswordChangeRequestDto request,
            CancellationToken cancellationToken = default) => throw Failure();

        public Task<PasswordChangeResult> ChangePasswordAsync(
            ClaimsPrincipal principal,
            PasswordChangeRequestDto request,
            CancellationToken cancellationToken = default) => throw Failure();

        public Task<bool> SignOutAsync(
            ClaimsPrincipal principal,
            CancellationToken cancellationToken = default) => throw Failure();
    }
}
