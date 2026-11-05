using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Services.IServices;
using TransportManager.Api.Services.Models;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Controllers;

public sealed class AdministratorRecoveryTests
{
    private const string Username = "administrator";
    private const string NewPassword = "NovaLozinka7#";
    private const string AuthenticationCookieName = "__Host-TransportManager.Auth";

    [Fact]
    public async Task Recovery_revokes_every_existing_session_including_a_replayed_ticket_with_an_absolute_deadline()
    {
        await using var factory = await CreateFactoryAsync();
        await RecoveryTestData.SeedUserAsync(factory.Services, Username, [UserRoles.Administrator]);
        using var firstClient = factory.CreateHttpsClient();
        using var secondClient = factory.CreateHttpsClient();
        var firstSignIn = await SignInAsync(firstClient, RecoveryTestData.OriginalPassword);
        Assert.Equal(HttpStatusCode.OK, firstSignIn.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(secondClient, RecoveryTestData.OriginalPassword)).StatusCode);
        var replayedCookie = ReadAuthenticationCookie(firstSignIn);

        // The tickets carry the Slice 06 absolute deadline and are still well within it.
        factory.TimeProvider.Advance(TimeSpan.FromMinutes(10));
        var session = await (await firstClient.GetAsync("/api/auth/session")).Content.ReadFromJsonAsync<CurrentSessionDto>();
        Assert.NotNull(session);
        Assert.True(session.AbsoluteExpiresInSeconds > 0);
        Assert.Equal(HttpStatusCode.NoContent, (await secondClient.GetAsync("/api/application/access")).StatusCode);

        Assert.Equal(AdministratorRecoveryResult.Succeeded, await RecoverAsync(factory));

        Assert.Equal(HttpStatusCode.Unauthorized, (await firstClient.GetAsync("/api/auth/session")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await secondClient.GetAsync("/api/application/access")).StatusCode);
        using var replayClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false
        });
        using var replay = new HttpRequestMessage(HttpMethod.Get, "/api/auth/session");
        replay.Headers.Add("Cookie", replayedCookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await replayClient.SendAsync(replay)).StatusCode);
    }

    [Fact]
    public async Task Recovered_administrator_gets_a_restricted_session_must_replace_the_password_and_sign_in_again()
    {
        await using var factory = await CreateFactoryAsync();
        await RecoveryTestData.SeedUserAsync(
            factory.Services, Username, [UserRoles.Administrator], isActive: false,
            lockoutEnd: factory.TimeProvider.GetUtcNow().AddHours(1));
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(client, RecoveryTestData.OriginalPassword)).StatusCode);

        Assert.Equal(AdministratorRecoveryResult.Succeeded, await RecoverAsync(factory));

        Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(client, RecoveryTestData.OriginalPassword)).StatusCode);
        var restricted = await SignInAsync(client, RecoveryTestData.RecoveryPassword);
        Assert.Equal(HttpStatusCode.OK, restricted.StatusCode);
        var restrictedSession = await restricted.Content.ReadFromJsonAsync<CurrentSessionDto>();
        Assert.NotNull(restrictedSession);
        Assert.True(restrictedSession.RequiresPasswordChange);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/application/access")).StatusCode);

        Assert.Equal(
            HttpStatusCode.NoContent,
            (await PostWithTokenAsync(
                client,
                "/api/auth/mandatory-password-change",
                new MandatoryPasswordChangeRequestDto { NewPassword = NewPassword, ConfirmNewPassword = NewPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/session")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(client, RecoveryTestData.RecoveryPassword)).StatusCode);

        var normal = await SignInAsync(client, NewPassword);
        Assert.Equal(HttpStatusCode.OK, normal.StatusCode);
        var normalSession = await normal.Content.ReadFromJsonAsync<CurrentSessionDto>();
        Assert.NotNull(normalSession);
        Assert.False(normalSession.RequiresPasswordChange);
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync("/api/application/access")).StatusCode);
    }

    [Fact]
    public async Task Recovery_resets_the_failure_counter_so_one_wrong_sign_in_does_not_lock_the_account()
    {
        await using var factory = await CreateFactoryAsync();
        // One failure below the lockout threshold before recovery.
        await RecoveryTestData.SeedUserAsync(
            factory.Services, Username, [UserRoles.Administrator], accessFailedCount: 4);

        Assert.Equal(AdministratorRecoveryResult.Succeeded, await RecoverAsync(factory));

        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync(client, "PogresnaLozinka1!")).StatusCode);

        var afterWrongAttempt = await RecoveryTestData.SnapshotAsync(factory.Services, Username);
        Assert.Equal(1, afterWrongAttempt.AccessFailedCount);
        Assert.Null(afterWrongAttempt.LockoutEnd);
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, RecoveryTestData.RecoveryPassword)).StatusCode);
    }

    [Fact]
    public async Task Sign_in_and_recovery_apply_the_same_single_role_rule()
    {
        await using var factory = await CreateFactoryAsync();
        await RecoveryTestData.SeedUserAsync(
            factory.Services, "visestruki", [UserRoles.Administrator, UserRoles.Operator]);
        await RecoveryTestData.SeedUserAsync(factory.Services, Username, [UserRoles.Administrator]);
        using var client = factory.CreateHttpsClient();

        // The multi-role account: rejected by sign-in for its role assignment and by recovery.
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await SignInAsync(client, RecoveryTestData.OriginalPassword, "visestruki")).StatusCode);
        Assert.Contains(
            factory.LoggerProvider.Entries,
            log => log.Contains("InvalidRoleAssignment", StringComparison.Ordinal));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IAdministratorRecoveryService>();
            Assert.False(await service.IsEligibleAsync("visestruki"));
            Assert.Equal(
                AdministratorRecoveryResult.NotEligible,
                (await service.RecoverAsync(new AdministratorRecoveryRequest(
                    "visestruki", RecoveryTestData.RecoveryPassword, FakeProcessIdentity.AccountName))).Result);
        }

        // The account recovery accepts can sign in after recovery.
        Assert.Equal(AdministratorRecoveryResult.Succeeded, await RecoverAsync(factory));
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, RecoveryTestData.RecoveryPassword)).StatusCode);
    }

    [Fact]
    public async Task No_web_endpoint_exposes_recovery()
    {
        await using var factory = await CreateFactoryAsync();

        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints;

        Assert.NotEmpty(endpoints);
        Assert.All(endpoints, endpoint =>
        {
            Assert.DoesNotContain("recover", endpoint.DisplayName ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            if (endpoint is RouteEndpoint routeEndpoint)
            {
                Assert.DoesNotContain(
                    "recover",
                    routeEndpoint.RoutePattern.RawText ?? string.Empty,
                    StringComparison.OrdinalIgnoreCase);
            }
        });
    }

    private static async Task<AuthenticationWebApplicationFactory> CreateFactoryAsync()
    {
        var factory = new AuthenticationWebApplicationFactory();
        await factory.InitializeDatabaseAsync();
        return factory;
    }

    private static async Task<AdministratorRecoveryResult> RecoverAsync(AuthenticationWebApplicationFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var outcome = await scope.ServiceProvider
            .GetRequiredService<IAdministratorRecoveryService>()
            .RecoverAsync(new AdministratorRecoveryRequest(
                Username,
                RecoveryTestData.RecoveryPassword,
                FakeProcessIdentity.AccountName));
        return outcome.Result;
    }

    private static Task<HttpResponseMessage> SignInAsync(
        HttpClient client,
        string password,
        string username = Username) =>
        PostWithTokenAsync(client, "/api/auth/sign-in", new SignInRequestDto { Username = username, Password = password });

    private static async Task<HttpResponseMessage> PostWithTokenAsync(HttpClient client, string path, object body)
    {
        var token = await client.GetFromJsonAsync<AntiforgeryTokenDto>("/api/auth/antiforgery");
        Assert.NotNull(token);
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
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
