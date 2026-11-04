using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using TransportManager.Api.Domain;
using TransportManager.Api.Services.Models;
using TransportManager.Api.Startup;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Controllers;

public sealed class SessionLifetimeTests
{
    private const string Password = "Privremena1!";
    private const string AuthenticationCookieName = "__Host-TransportManager.Auth";
    private const int IdleSeconds = 30 * 60;
    private const int AbsoluteSeconds = 8 * 60 * 60;
    private const int WarningLeadSeconds = 5 * 60;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Sign_in_reports_the_full_idle_and_absolute_lifetime(bool requiresPasswordChange)
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange);
        using var client = factory.CreateHttpsClient();

        var response = await SignInAsync(client);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var session = await response.Content.ReadFromJsonAsync<CurrentSessionDto>();
        Assert.NotNull(session);
        Assert.Equal(requiresPasswordChange, session.RequiresPasswordChange);
        Assert.Equal(IdleSeconds, session.IdleExpiresInSeconds);
        Assert.Equal(AbsoluteSeconds, session.AbsoluteExpiresInSeconds);
        Assert.Equal(WarningLeadSeconds, session.WarningLeadSeconds);
    }

    [Fact]
    public async Task Reading_the_session_is_passive_and_the_cookie_handler_expires_the_idle_ticket()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: false);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client)).StatusCode);

        factory.TimeProvider.Advance(TimeSpan.FromMinutes(20));
        var first = await client.GetAsync("/api/auth/session");
        var second = await client.GetAsync("/api/auth/session");

        foreach (var response in new[] { first, second })
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            AssertNoStore(response);
            Assert.Empty(IssuedAuthenticationCookies(response));
            var session = await response.Content.ReadFromJsonAsync<CurrentSessionDto>();
            Assert.NotNull(session);
            Assert.Equal(10 * 60, session.IdleExpiresInSeconds);
            Assert.Equal(AbsoluteSeconds - 20 * 60, session.AbsoluteExpiresInSeconds);
        }

        // 31 minutes after sign-in the absolute deadline is far away, so only the cookie
        // handler's own expiry check (driven by the injected TimeProvider) can reject it.
        factory.TimeProvider.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/session")).StatusCode);
        Assert.Contains(
            factory.LoggerProvider.Entries,
            entry => entry.Contains("Ticket expired", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Activity_renews_the_idle_period_without_moving_the_absolute_deadline(
        bool requiresPasswordChange)
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client)).StatusCode);

        factory.TimeProvider.Advance(TimeSpan.FromMinutes(20));
        var renewal = await RenewAsync(client);

        Assert.Equal(HttpStatusCode.OK, renewal.StatusCode);
        AssertNoStore(renewal);
        Assert.Single(IssuedAuthenticationCookies(renewal));
        var lifetime = await renewal.Content.ReadFromJsonAsync<SessionLifetimeDto>();
        Assert.NotNull(lifetime);
        Assert.Equal(IdleSeconds, lifetime.IdleExpiresInSeconds);
        Assert.Equal(AbsoluteSeconds - 20 * 60, lifetime.AbsoluteExpiresInSeconds);
        Assert.Equal(WarningLeadSeconds, lifetime.WarningLeadSeconds);
        Assert.Contains(
            factory.LoggerProvider.Entries,
            entry => entry.StartsWith("Session idle period renewed for user", StringComparison.Ordinal));

        factory.TimeProvider.Advance(TimeSpan.FromMinutes(29));
        var session = await client.GetFromJsonAsync<CurrentSessionDto>("/api/auth/session");
        Assert.NotNull(session);
        Assert.Equal(60, session.IdleExpiresInSeconds);

        factory.TimeProvider.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/session")).StatusCode);
    }

    [Fact]
    public async Task Renewal_is_capped_at_the_absolute_deadline_which_ends_every_session()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: false);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client)).StatusCode);

        SessionLifetimeDto? lifetime = null;
        for (var elapsed = 25; elapsed < 8 * 60; elapsed += 25)
        {
            factory.TimeProvider.Advance(TimeSpan.FromMinutes(25));
            var renewal = await RenewAsync(client);
            Assert.Equal(HttpStatusCode.OK, renewal.StatusCode);
            lifetime = await renewal.Content.ReadFromJsonAsync<SessionLifetimeDto>();
            Assert.NotNull(lifetime);
            Assert.Equal(AbsoluteSeconds - elapsed * 60, lifetime.AbsoluteExpiresInSeconds);
            Assert.True(lifetime.IdleExpiresInSeconds <= lifetime.AbsoluteExpiresInSeconds);
        }

        // The last renewal happened 7 h 55 min after sign-in: idle is capped to the
        // five minutes that remain until the absolute deadline.
        Assert.NotNull(lifetime);
        Assert.Equal(5 * 60, lifetime.AbsoluteExpiresInSeconds);
        Assert.Equal(5 * 60, lifetime.IdleExpiresInSeconds);

        factory.TimeProvider.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/session")).StatusCode);
        var lateRenewal = await RenewAsync(client);
        Assert.Equal(HttpStatusCode.Unauthorized, lateRenewal.StatusCode);
        Assert.Empty(IssuedAuthenticationCookies(lateRenewal));
    }

    [Fact]
    public async Task Continuation_after_idle_expiry_creates_no_new_session()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: false);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client)).StatusCode);

        factory.TimeProvider.Advance(TimeSpan.FromMinutes(31));
        var renewal = await RenewAsync(client);

        Assert.Equal(HttpStatusCode.Unauthorized, renewal.StatusCode);
        Assert.Empty(IssuedAuthenticationCookies(renewal));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/session")).StatusCode);
    }

    [Fact]
    public async Task Continuation_of_a_revoked_session_is_unauthorized()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: false);
        using var revokedClient = factory.CreateHttpsClient();
        using var signingOutClient = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(revokedClient)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(signingOutClient)).StatusCode);
        var token = await GetTokenAsync(revokedClient);

        Assert.Equal(HttpStatusCode.NoContent, (await SignOutAsync(signingOutClient)).StatusCode);
        var renewal = await RenewAsync(revokedClient, token);

        Assert.Equal(HttpStatusCode.Unauthorized, renewal.StatusCode);
        Assert.Empty(IssuedAuthenticationCookies(renewal));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("invalid-token")]
    public async Task Missing_or_invalid_antiforgery_token_is_rejected_without_renewal(string? token)
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory, requiresPasswordChange: false);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client)).StatusCode);

        factory.TimeProvider.Advance(TimeSpan.FromMinutes(20));
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/session/activity");
        if (token is not null)
        {
            request.Headers.Add("X-CSRF-TOKEN", token);
        }

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(IssuedAuthenticationCookies(response));
        var session = await client.GetFromJsonAsync<CurrentSessionDto>("/api/auth/session");
        Assert.NotNull(session);
        Assert.Equal(10 * 60, session.IdleExpiresInSeconds);
    }

    [Fact]
    public async Task Anonymous_continuation_is_unauthorized()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = factory.CreateHttpsClient();

        var response = await RenewAsync(client);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(IssuedAuthenticationCookies(response));
    }

    [Fact]
    public async Task Development_honours_configured_durations()
    {
        await using var factory = await CreateFactoryAsync("Development", ShortDurations);
        await CreateUserAsync(factory, requiresPasswordChange: false);
        using var client = factory.CreateHttpsClient();

        var session = await (await SignInAsync(client)).Content.ReadFromJsonAsync<CurrentSessionDto>();

        Assert.NotNull(session);
        Assert.Equal(3 * 60, session.IdleExpiresInSeconds);
        Assert.Equal(8 * 60, session.AbsoluteExpiresInSeconds);
        Assert.Equal(60, session.WarningLeadSeconds);
        factory.TimeProvider.Advance(TimeSpan.FromMinutes(3) + TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/session")).StatusCode);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task Other_environments_ignore_configured_durations(string environment)
    {
        await using var factory = await CreateFactoryAsync(environment, ShortDurations);
        await CreateUserAsync(factory, requiresPasswordChange: false);
        using var client = factory.CreateHttpsClient();

        var session = await (await SignInAsync(client)).Content.ReadFromJsonAsync<CurrentSessionDto>();

        Assert.NotNull(session);
        Assert.Equal(IdleSeconds, session.IdleExpiresInSeconds);
        Assert.Equal(AbsoluteSeconds, session.AbsoluteExpiresInSeconds);
        Assert.Equal(WarningLeadSeconds, session.WarningLeadSeconds);
    }

    [Theory]
    [InlineData("00:03:00", "00:03:00", "00:08:00")]
    [InlineData("00:01:00", "00:08:00", "00:08:00")]
    [InlineData("00:00:00", "00:03:00", "00:08:00")]
    public async Task Invalid_development_durations_fail_at_startup(
        string warningLead,
        string idleTimeout,
        string absoluteLifetime)
    {
        var durations = new Dictionary<string, string?>
        {
            ["SessionLifetime:WarningLead"] = warningLead,
            ["SessionLifetime:IdleTimeout"] = idleTimeout,
            ["SessionLifetime:AbsoluteLifetime"] = absoluteLifetime
        };
        await using var factory = new AuthenticationWebApplicationFactory(
            configurationOverrides: durations);

        // The host does not start; Program reports the startup failure and exits.
        Assert.ThrowsAny<Exception>(() => factory.Server);

        // The cause is the session lifetime validation.
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(durations).Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IHostEnvironment>(new DevelopmentEnvironment());
        services.AddTransportManager(configuration);
        await using var provider = services.BuildServiceProvider();
        var validation = Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IOptions<SessionLifetimeOptions>>().Value);
        Assert.Contains("WarningLead < IdleTimeout < AbsoluteLifetime", validation.Message, StringComparison.Ordinal);
    }

    private sealed class DevelopmentEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "TransportManager.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static readonly IReadOnlyDictionary<string, string?> ShortDurations =
        new Dictionary<string, string?>
        {
            ["SessionLifetime:IdleTimeout"] = "00:03:00",
            ["SessionLifetime:AbsoluteLifetime"] = "00:08:00",
            ["SessionLifetime:WarningLead"] = "00:01:00"
        };

    private static async Task<AuthenticationWebApplicationFactory> CreateFactoryAsync(
        string environment = "Development",
        IReadOnlyDictionary<string, string?>? configurationOverrides = null)
    {
        var factory = new AuthenticationWebApplicationFactory(
            environment,
            configurationOverrides: configurationOverrides);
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
            IsActive = true,
            MustChangePassword = requiresPasswordChange
        };
        Assert.True((await userManager.CreateAsync(user, Password)).Succeeded);
        Assert.True((await userManager.AddToRoleAsync(user, UserRoles.Administrator)).Succeeded);
    }

    private static async Task<string> GetTokenAsync(HttpClient client)
    {
        var token = await client.GetFromJsonAsync<AntiforgeryTokenDto>("/api/auth/antiforgery");
        Assert.NotNull(token);
        return token.RequestToken;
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

    private static async Task<HttpResponseMessage> RenewAsync(HttpClient client, string? token = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/session/activity");
        request.Headers.Add("X-CSRF-TOKEN", token ?? await GetTokenAsync(client));
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> SignOutAsync(HttpClient client)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-out");
        request.Headers.Add("X-CSRF-TOKEN", await GetTokenAsync(client));
        return await client.SendAsync(request);
    }

    private static void AssertNoStore(HttpResponseMessage response)
    {
        Assert.NotNull(response.Headers.CacheControl);
        Assert.True(response.Headers.CacheControl.NoStore);
    }

    // Authentication cookies that carry a ticket; a deletion cookie would not count.
    private static string[] IssuedAuthenticationCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies
                .Where(value => value.StartsWith($"{AuthenticationCookieName}=", StringComparison.Ordinal))
                .Where(value => !value.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase))
                .ToArray()
            : [];
}
