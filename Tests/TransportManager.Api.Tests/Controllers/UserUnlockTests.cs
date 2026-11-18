using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Controllers;

public sealed class UserUnlockTests
{
    private const string Password = RecoveryTestData.OriginalPassword;
    private const string AdminUsername = "admin";
    private const string TargetUsername = "zakljucani";

    private const string InactiveMessage = "Nalog je neaktivan i ne može se otključati.";

    public enum RejectedWriter
    {
        Anonymous,
        RestrictedAdministrator,
        Operator
    }

    [Fact]
    public async Task Unlocking_a_locked_account_returns_200_with_the_user_and_clears_only_the_lockout_fields()
    {
        await using var factory = await CreateFactoryAsync();
        // A lockout that is still running (the web host uses the system clock).
        var lockoutEnd = DateTimeOffset.UtcNow.AddHours(1);
        await SeedTargetAsync(factory, lockoutEnd: lockoutEnd, accessFailedCount: 3);
        var before = await FindUserAsync(factory, TargetUsername);
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostUnlockAsync(client, before.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        var stored = await FindUserAsync(factory, TargetUsername);
        using (var body = await ReadJsonAsync(response))
        {
            var user = body.RootElement;
            Assert.Equal(before.Id, user.GetProperty("id").GetString());
            Assert.Equal(TargetUsername, user.GetProperty("username").GetString());
            Assert.Equal(UserRoles.Operator, user.GetProperty("role").GetString());
            Assert.True(user.GetProperty("isActive").GetBoolean());
            Assert.False(user.GetProperty("isLockedOut").GetBoolean());
            Assert.False(user.GetProperty("mustChangePassword").GetBoolean());
            Assert.False(user.TryGetProperty("temporaryPassword", out _));
            Assert.False(user.TryGetProperty("securityStamp", out _));
            Assert.Equal(stored.ConcurrencyStamp, user.GetProperty("concurrencyStamp").GetString());
        }

        // Only the lockout and the failed-access count change; the password hash and the security
        // stamp stay, and so do the profile, the role, and the lockout setting.
        Assert.Equal(
            snapshot with { LockoutEnd = null, AccessFailedCount = 0 },
            await RecoveryTestData.SnapshotAsync(factory.Services, TargetUsername));

        var admin = await FindUserAsync(factory, AdminUsername);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal(AuditActorTypes.SignedInUser, entry.ActorType);
        Assert.Equal(admin.Id, entry.ActorUserId);
        Assert.Equal(AdminUsername, entry.ActorName);
        Assert.Equal("UserUnlocked", entry.Operation);
        Assert.Equal(AuditEntityTypes.User, entry.EntityType);
        Assert.Equal(before.Id, entry.EntityId);
        Assert.Equal(TargetUsername, entry.EntityKey);
        AssertUnlockChanges(entry.Changes, before.LockoutEnd!.Value, previousAccessFailedCount: 3);
        foreach (var secret in new[] { before.SecurityStamp!, before.PasswordHash!, before.ConcurrencyStamp!, stored.ConcurrencyStamp! })
        {
            Assert.DoesNotContain(secret, entry.Changes, StringComparison.Ordinal);
        }

        Assert.Contains(
            factory.LoggerProvider.Entries,
            logEntry => logEntry.Contains($"User {before.Id} unlocked by administrator {admin.Id}", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_locked_account_with_no_failed_attempts_records_only_the_lockout_end()
    {
        await using var factory = await CreateFactoryAsync();
        // Identity resets the failed-access count when it locks an account, so this is the usual case.
        await SeedTargetAsync(factory, lockoutEnd: DateTimeOffset.UtcNow.AddHours(1), accessFailedCount: 0);
        var before = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        Assert.Equal(HttpStatusCode.OK, (await PostUnlockAsync(client, before.Id)).StatusCode);

        var stored = await FindUserAsync(factory, TargetUsername);
        Assert.Null(stored.LockoutEnd);
        Assert.Equal(0, stored.AccessFailedCount);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        AssertUnlockChanges(entry.Changes, before.LockoutEnd!.Value, previousAccessFailedCount: 0);
    }

    [Fact]
    public async Task A_locked_account_with_failed_attempts_also_records_the_failed_access_count()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory, lockoutEnd: DateTimeOffset.UtcNow.AddHours(1), accessFailedCount: 2);
        var before = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        Assert.Equal(HttpStatusCode.OK, (await PostUnlockAsync(client, before.Id)).StatusCode);

        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        AssertUnlockChanges(entry.Changes, before.LockoutEnd!.Value, previousAccessFailedCount: 2);
    }

    [Fact]
    public async Task After_an_unlock_the_user_signs_in_with_the_existing_password_and_existing_sessions_stay_valid()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory);
        // A session opened before the lockout.
        using var existingSession = factory.CreateHttpsClient();
        await SignInAsync(existingSession, TargetUsername);
        // Locked directly, without touching the security stamp, as Identity does on the fifth failure.
        await UpdateStoredUserAsync(factory, TargetUsername, user => user.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(15));
        using var locked = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await TrySignInAsync(locked, TargetUsername, Password)).StatusCode);
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        Assert.Equal(HttpStatusCode.OK, (await PostUnlockAsync(client, target.Id)).StatusCode);

        using var userClient = factory.CreateHttpsClient();
        var signIn = await TrySignInAsync(userClient, TargetUsername, Password);
        Assert.Equal(HttpStatusCode.OK, signIn.StatusCode);
        var session = await signIn.Content.ReadFromJsonAsync<CurrentSessionDto>();
        Assert.NotNull(session);
        Assert.False(session.RequiresPasswordChange);
        // A normal session is allowed into the application (204), for the new and the earlier session.
        Assert.Equal(HttpStatusCode.NoContent, (await userClient.GetAsync("/api/application/access")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await existingSession.GetAsync("/api/application/access")).StatusCode);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 2)]
    public async Task An_account_that_is_not_locked_returns_200_unchanged_writes_nothing_and_adds_no_audit_entry(
        bool expiredLockout,
        int accessFailedCount)
    {
        await using var factory = await CreateFactoryAsync();
        // Either no lockout at all, or one that has already ended with failures still counted.
        await SeedTargetAsync(
            factory,
            lockoutEnd: expiredLockout ? DateTimeOffset.UtcNow.AddHours(-1) : null,
            accessFailedCount: accessFailedCount);
        var target = await FindUserAsync(factory, TargetUsername);
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostUnlockAsync(client, target.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        using (var body = await ReadJsonAsync(response))
        {
            Assert.Equal(target.Id, body.RootElement.GetProperty("id").GetString());
            Assert.False(body.RootElement.GetProperty("isLockedOut").GetBoolean());
            Assert.Equal(target.ConcurrencyStamp, body.RootElement.GetProperty("concurrencyStamp").GetString());
        }

        await AssertNothingWrittenAsync(factory, TargetUsername, snapshot, target.ConcurrencyStamp!);
        Assert.DoesNotContain(
            factory.LoggerProvider.Entries,
            logEntry => logEntry.Contains("unlocked by administrator", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_deactivated_account_returns_400_account_inactive_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory, isActive: false, lockoutEnd: DateTimeOffset.UtcNow.AddHours(1), accessFailedCount: 2);
        var target = await FindUserAsync(factory, TargetUsername);
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostUnlockAsync(client, target.Id);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "ACCOUNT_INACTIVE", InactiveMessage);
        await AssertNothingWrittenAsync(factory, TargetUsername, snapshot, target.ConcurrencyStamp!);
    }

    [Fact]
    public async Task The_administrators_own_account_returns_403_even_when_locked_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);
        // Locked after the sign-in; the session stays valid because the security stamp is unchanged.
        await UpdateStoredUserAsync(factory, AdminUsername, user => user.LockoutEnd = DateTimeOffset.UtcNow.AddHours(1));
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, AdminUsername);
        var admin = await FindUserAsync(factory, AdminUsername);

        var response = await PostUnlockAsync(client, admin.Id);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(
            response,
            "OWN_ACCOUNT_ACTION_FORBIDDEN",
            "Ovu radnju nad vašim nalogom može da izvrši drugi administrator.");
        await AssertNothingWrittenAsync(factory, AdminUsername, snapshot, admin.ConcurrencyStamp!);
    }

    [Fact]
    public async Task An_unknown_id_returns_404_user_not_found()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostUnlockAsync(client, "nepostojeci-id");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "USER_NOT_FOUND", "Korisnik nije pronađen.");
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Fact]
    public async Task Missing_or_invalid_antiforgery_token_returns_400_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory, lockoutEnd: DateTimeOffset.UtcNow.AddHours(1));
        var target = await FindUserAsync(factory, TargetUsername);
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var missing = await PostUnlockAsync(client, target.Id, includeToken: false);
        var invalid = await PostUnlockAsync(client, target.Id, token: "neispravan-token");

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await AssertNothingWrittenAsync(factory, TargetUsername, snapshot, target.ConcurrencyStamp!);
    }

    [Theory]
    [InlineData(RejectedWriter.Anonymous, HttpStatusCode.Unauthorized)]
    [InlineData(RejectedWriter.RestrictedAdministrator, HttpStatusCode.Forbidden)]
    [InlineData(RejectedWriter.Operator, HttpStatusCode.Forbidden)]
    public async Task Unlock_is_rejected_by_the_administrator_policy(RejectedWriter writer, HttpStatusCode expected)
    {
        await using var factory = await CreateFactoryAsync();
        await RecoveryTestData.SeedUserAsync(factory.Services, "ogranicen", [UserRoles.Administrator], mustChangePassword: true);
        await RecoveryTestData.SeedUserAsync(factory.Services, "operater", [UserRoles.Operator]);
        await SeedTargetAsync(factory, lockoutEnd: DateTimeOffset.UtcNow.AddHours(1));
        var target = await FindUserAsync(factory, TargetUsername);
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, TargetUsername);
        using var client = factory.CreateHttpsClient();
        switch (writer)
        {
            case RejectedWriter.RestrictedAdministrator:
                await SignInAsync(client, "ogranicen");
                break;
            case RejectedWriter.Operator:
                await SignInAsync(client, "operater");
                break;
        }

        var response = await PostUnlockAsync(client, target.Id);

        Assert.Equal(expected, response.StatusCode);
        AssertNoStore(response);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        await AssertNothingWrittenAsync(factory, TargetUsername, snapshot, target.ConcurrencyStamp!);
    }

    [Fact]
    public async Task Deactivated_acting_administrator_gets_401_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory, lockoutEnd: DateTimeOffset.UtcNow.AddHours(1));
        var target = await FindUserAsync(factory, TargetUsername);
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);
        var token = await GetTokenAsync(client);
        // Written directly: the security stamp stays the same, so only the in-transaction
        // re-check can notice the deactivation.
        await UpdateStoredUserAsync(factory, AdminUsername, user => user.IsActive = false);

        var response = await PostUnlockAsync(client, target.Id, token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        await AssertNothingWrittenAsync(factory, TargetUsername, snapshot, target.ConcurrencyStamp!);
    }

    [Fact]
    public async Task Acting_administrator_with_a_changed_security_stamp_gets_401_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory, lockoutEnd: DateTimeOffset.UtcNow.AddHours(1));
        var target = await FindUserAsync(factory, TargetUsername);
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);
        var token = await GetTokenAsync(client);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = await userManager.FindByNameAsync(AdminUsername);
            Assert.True((await userManager.UpdateSecurityStampAsync(admin!)).Succeeded);
        }

        var response = await PostUnlockAsync(client, target.Id, token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        await AssertNothingWrittenAsync(factory, TargetUsername, snapshot, target.ConcurrencyStamp!);
    }

    [Fact]
    public async Task Demoted_acting_administrator_gets_an_empty_403_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory, lockoutEnd: DateTimeOffset.UtcNow.AddHours(1));
        var target = await FindUserAsync(factory, TargetUsername);
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);
        var token = await GetTokenAsync(client);
        // Changed directly, without rotating the stamp, so only the in-transaction re-check can
        // notice the demotion.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = await userManager.FindByNameAsync(AdminUsername);
            Assert.True((await userManager.RemoveFromRoleAsync(admin!, UserRoles.Administrator)).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(admin!, UserRoles.Operator)).Succeeded);
        }

        var response = await PostUnlockAsync(client, target.Id, token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        await AssertNothingWrittenAsync(factory, TargetUsername, snapshot, target.ConcurrencyStamp!);
    }

    [Fact]
    public async Task Exhausted_busy_retries_return_503_database_busy_and_commit_nothing()
    {
        await using var factory = await CreateFactoryAsync(busyTimeoutSeconds: 1);
        await SeedTargetAsync(factory, lockoutEnd: DateTimeOffset.UtcNow.AddHours(1), accessFailedCount: 2);
        var target = await FindUserAsync(factory, TargetUsername);
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);
        var token = await GetTokenAsync(client);

        HttpResponseMessage response;
        await using (var writeLock = await AcquireWriteLockAsync(factory.DatabasePath))
        {
            response = await PostUnlockAsync(client, target.Id, token);
            await ExecuteAsync(writeLock, "ROLLBACK;");
        }

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(
            response,
            "DATABASE_BUSY",
            "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.");
        Assert.Contains(
            factory.LoggerProvider.Entries,
            entry => entry.Contains("UserUnlockTransaction exhausted its retry budget after 3 attempts", StringComparison.Ordinal));
        await AssertNothingWrittenAsync(factory, TargetUsername, snapshot, target.ConcurrencyStamp!);
    }

    /// <summary>
    /// Only the fields that changed (confirmed by the user in Slice 10): <c>LockoutEnd</c> always,
    /// and <c>AccessFailedCount</c> only when it was not already 0.
    /// </summary>
    private static void AssertUnlockChanges(string changes, DateTimeOffset previousLockoutEnd, int previousAccessFailedCount)
    {
        using var document = JsonDocument.Parse(changes);
        var root = document.RootElement;
        string[] expected = previousAccessFailedCount == 0
            ? ["LockoutEnd"]
            : ["LockoutEnd", "AccessFailedCount"];
        Assert.Equal(expected, root.EnumerateObject().Select(property => property.Name).ToArray());

        var lockoutEnd = root.GetProperty("LockoutEnd");
        Assert.Equal(previousLockoutEnd, lockoutEnd.GetProperty("Old").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.Null, lockoutEnd.GetProperty("New").ValueKind);

        if (previousAccessFailedCount != 0)
        {
            var accessFailedCount = root.GetProperty("AccessFailedCount");
            Assert.Equal(previousAccessFailedCount, accessFailedCount.GetProperty("Old").GetInt32());
            Assert.Equal(0, accessFailedCount.GetProperty("New").GetInt32());
        }
    }

    /// <summary>Every stored field, the roles, and the version are unchanged, and nothing was audited.</summary>
    private static async Task AssertNothingWrittenAsync(
        AuthenticationWebApplicationFactory factory,
        string username,
        AccountSnapshot expected,
        string expectedConcurrencyStamp)
    {
        Assert.Equal(expected, await RecoveryTestData.SnapshotAsync(factory.Services, username));
        Assert.Equal(expectedConcurrencyStamp, (await FindUserAsync(factory, username)).ConcurrencyStamp);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    private static Task SeedTargetAsync(
        AuthenticationWebApplicationFactory factory,
        bool isActive = true,
        DateTimeOffset? lockoutEnd = null,
        int accessFailedCount = 0) =>
        RecoveryTestData.SeedUserAsync(
            factory.Services,
            TargetUsername,
            [UserRoles.Operator],
            isActive: isActive,
            lockoutEnd: lockoutEnd,
            accessFailedCount: accessFailedCount,
            email: "zakljucani@firma.rs");

    private static async Task AssertApiErrorAsync(HttpResponseMessage response, string code, string message)
    {
        using var body = await ReadJsonAsync(response);
        Assert.Equal(code, body.RootElement.GetProperty("code").GetString());
        Assert.Equal(message, body.RootElement.GetProperty("message").GetString());
    }

    private static async Task<HttpResponseMessage> PostUnlockAsync(
        HttpClient client,
        string id,
        string? token = null,
        bool includeToken = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/users/{id}/unlock");
        if (includeToken)
        {
            request.Headers.Add("X-CSRF-TOKEN", token ?? await GetTokenAsync(client));
        }

        return await client.SendAsync(request);
    }

    private static async Task<AuthenticationWebApplicationFactory> CreateFactoryAsync(int busyTimeoutSeconds = 5)
    {
        var factory = new AuthenticationWebApplicationFactory(busyTimeoutSeconds: busyTimeoutSeconds);
        try
        {
            await factory.InitializeDatabaseAsync();
            await RecoveryTestData.SeedUserAsync(factory.Services, AdminUsername, [UserRoles.Administrator]);
            return factory;
        }
        catch
        {
            // The caller never receives the factory, so a failed setup must not leave its database behind.
            await factory.DisposeAsync();
            throw;
        }
    }

    private static async Task UpdateStoredUserAsync(
        AuthenticationWebApplicationFactory factory,
        string username,
        Action<ApplicationUser> update)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await dbContext.Users.SingleAsync(candidate => candidate.UserName == username);
        update(stored);
        await dbContext.SaveChangesAsync();
    }

    private static async Task<ApplicationUser> FindUserAsync(AuthenticationWebApplicationFactory factory, string username)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var user = await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByNameAsync(username);
        Assert.NotNull(user);
        return user;
    }

    private static async Task<HttpClient> SignInAdministratorAsync(AuthenticationWebApplicationFactory factory)
    {
        var client = factory.CreateHttpsClient();
        await SignInAsync(client, AdminUsername);
        return client;
    }

    private static async Task SignInAsync(HttpClient client, string username, string password = Password) =>
        Assert.Equal(HttpStatusCode.OK, (await TrySignInAsync(client, username, password)).StatusCode);

    private static async Task<HttpResponseMessage> TrySignInAsync(HttpClient client, string username, string password)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-in")
        {
            Content = JsonContent.Create(new SignInRequestDto { Username = username, Password = password })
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
        var connection = new SqliteConnection($"Data Source={databasePath};Default Timeout=0;Pooling=False");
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

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    private static void AssertNoStore(HttpResponseMessage response)
    {
        Assert.True(response.Headers.CacheControl?.NoStore, "Cache-Control must contain no-store.");
        Assert.Contains("no-cache", response.Headers.Pragma.Select(value => value.Name));
    }
}
