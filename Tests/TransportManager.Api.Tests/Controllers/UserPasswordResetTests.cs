using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Controllers;

public sealed class UserPasswordResetTests
{
    private const string Password = RecoveryTestData.OriginalPassword;
    private const string AdminUsername = "admin";
    private const string TargetUsername = "zaboravni";

    private const string InactiveMessage = "Nalog je neaktivan. Da biste izdali novu lozinku, ponovo ga aktivirajte.";

    public enum RejectedWriter
    {
        Anonymous,
        RestrictedAdministrator,
        Operator
    }

    [Fact]
    public async Task Resetting_an_active_account_returns_200_with_the_user_and_a_new_temporary_password_and_writes_every_field()
    {
        await using var factory = await CreateFactoryAsync();
        // A lockout that is still running (the web host uses the system clock) and five failures.
        await SeedTargetAsync(factory, lockoutEnd: DateTimeOffset.UtcNow.AddHours(1), accessFailedCount: 5);
        var before = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostResetAsync(client, before.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(["user", "temporaryPassword"], body.RootElement.EnumerateObject().Select(property => property.Name).ToArray());
        var temporaryPassword = body.RootElement.GetProperty("temporaryPassword").GetString()!;
        AssertGeneratedPasswordFormat(temporaryPassword);

        var stored = await FindUserAsync(factory, TargetUsername);
        var user = body.RootElement.GetProperty("user");
        Assert.Equal(before.Id, user.GetProperty("id").GetString());
        Assert.Equal(TargetUsername, user.GetProperty("username").GetString());
        Assert.Equal(UserRoles.Operator, user.GetProperty("role").GetString());
        Assert.True(user.GetProperty("isActive").GetBoolean());
        Assert.True(user.GetProperty("mustChangePassword").GetBoolean());
        Assert.False(user.GetProperty("isLockedOut").GetBoolean());
        Assert.False(user.TryGetProperty("securityStamp", out _));
        Assert.Equal(stored.ConcurrencyStamp, user.GetProperty("concurrencyStamp").GetString());

        Assert.True(stored.IsActive);
        Assert.True(stored.MustChangePassword);
        Assert.Null(stored.LockoutEnd);
        Assert.Equal(0, stored.AccessFailedCount);
        Assert.NotEqual(before.SecurityStamp, stored.SecurityStamp);
        Assert.NotEqual(before.PasswordHash, stored.PasswordHash);
        Assert.True(await RecoveryTestData.CheckPasswordAsync(factory.Services, TargetUsername, temporaryPassword));
        // The profile, the role, and the lockout setting are not changed by a reset.
        Assert.Equal(before.FirstName, stored.FirstName);
        Assert.Equal(before.LastName, stored.LastName);
        Assert.Equal(before.Email, stored.Email);
        Assert.Equal(before.LockoutEnabled, stored.LockoutEnabled);
        Assert.Equal([UserRoles.Operator], await RolesAsync(factory, TargetUsername));

        var admin = await FindUserAsync(factory, AdminUsername);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal(AuditActorTypes.SignedInUser, entry.ActorType);
        Assert.Equal(admin.Id, entry.ActorUserId);
        Assert.Equal(AdminUsername, entry.ActorName);
        Assert.Equal("UserPasswordReset", entry.Operation);
        Assert.Equal(AuditEntityTypes.User, entry.EntityType);
        Assert.Equal(before.Id, entry.EntityId);
        Assert.Equal(TargetUsername, entry.EntityKey);
        AssertResetChanges(entry.Changes, lockoutCleared: true);
        foreach (var secret in new[]
                 {
                     temporaryPassword, before.SecurityStamp!, stored.SecurityStamp!, before.ConcurrencyStamp!,
                     stored.ConcurrencyStamp!, before.PasswordHash!, stored.PasswordHash!
                 })
        {
            Assert.DoesNotContain(secret, entry.Changes, StringComparison.Ordinal);
        }

        Assert.Contains(
            factory.LoggerProvider.Entries,
            logEntry => logEntry.Contains($"Password of user {before.Id} reset by administrator {admin.Id}", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_old_password_no_longer_signs_in_and_the_temporary_password_gives_a_restricted_session()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory);
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var temporaryPassword = await ResetAndReadPasswordAsync(client, target.Id);

        // The old password fails exactly like a wrong password.
        using var old = factory.CreateHttpsClient();
        var oldPassword = await TrySignInAsync(old, TargetUsername, Password);
        using var wrong = factory.CreateHttpsClient();
        var wrongPassword = await TrySignInAsync(wrong, AdminUsername, "Pogresna1!");
        Assert.Equal(HttpStatusCode.Unauthorized, oldPassword.StatusCode);
        Assert.Equal(await wrongPassword.Content.ReadAsStringAsync(), await oldPassword.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await old.GetAsync("/api/auth/session")).StatusCode);

        // The temporary password signs in to a session that only allows the password change.
        using var userClient = factory.CreateHttpsClient();
        var signIn = await TrySignInAsync(userClient, TargetUsername, temporaryPassword);
        Assert.Equal(HttpStatusCode.OK, signIn.StatusCode);
        var session = await signIn.Content.ReadFromJsonAsync<CurrentSessionDto>();
        Assert.NotNull(session);
        Assert.True(session.RequiresPasswordChange);
        Assert.Equal(HttpStatusCode.Forbidden, (await userClient.GetAsync("/api/application/access")).StatusCode);
    }

    [Fact]
    public async Task Every_existing_session_of_the_user_gets_401_on_its_next_request()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory);
        using var userClient = factory.CreateHttpsClient();
        await SignInAsync(userClient, TargetUsername);
        using var otherDevice = factory.CreateHttpsClient();
        await SignInAsync(otherDevice, TargetUsername);
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("/api/auth/session")).StatusCode);
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        Assert.Equal(HttpStatusCode.OK, (await PostResetAsync(client, target.Id)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await userClient.GetAsync("/api/auth/session")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await otherDevice.GetAsync("/api/application/access")).StatusCode);
        // The acting administrator's own session is not affected.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/users")).StatusCode);
    }

    [Fact]
    public async Task Without_a_running_lockout_the_audit_entry_records_only_the_password_and_stamp_facts()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory, accessFailedCount: 3, mustChangePassword: true);
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        Assert.Equal(HttpStatusCode.OK, (await PostResetAsync(client, target.Id)).StatusCode);

        var stored = await FindUserAsync(factory, TargetUsername);
        Assert.Equal(0, stored.AccessFailedCount);
        Assert.True(stored.MustChangePassword);
        AssertResetChanges(Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services)).Changes, lockoutCleared: false);
    }

    [Fact]
    public async Task An_expired_lockout_is_removed_but_not_recorded_as_a_cleared_lockout()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory, lockoutEnd: DateTimeOffset.UtcNow.AddHours(-1), accessFailedCount: 2);
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        Assert.Equal(HttpStatusCode.OK, (await PostResetAsync(client, target.Id)).StatusCode);

        Assert.Null((await FindUserAsync(factory, TargetUsername)).LockoutEnd);
        AssertResetChanges(Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services)).Changes, lockoutCleared: false);
    }

    [Fact]
    public async Task Temporary_password_appears_in_no_log_entry_at_any_level()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory);
        var target = await FindUserAsync(factory, TargetUsername);
        using var adminClient = await SignInAdministratorAsync(factory);
        var temporaryPassword = await ResetAndReadPasswordAsync(adminClient, target.Id);
        using var userClient = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await TrySignInAsync(userClient, TargetUsername, temporaryPassword)).StatusCode);

        var records = factory.LoggerProvider.Records;
        Assert.Contains(records, record => record.Message.Contains("reset by administrator", StringComparison.Ordinal));
        // Trace-level framework entries are captured too, so this covers every level.
        Assert.Contains(records, record => record.Level == Microsoft.Extensions.Logging.LogLevel.Trace
            || record.Level == Microsoft.Extensions.Logging.LogLevel.Debug);
        Assert.All(records, record =>
        {
            Assert.DoesNotContain(temporaryPassword, record.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(temporaryPassword, record.Exception?.ToString() ?? string.Empty, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Two_consecutive_resets_each_produce_a_new_password_and_their_own_audit_entry()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory);
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var first = await ResetAndReadPasswordAsync(client, target.Id);
        var afterFirst = await FindUserAsync(factory, TargetUsername);
        var second = await ResetAndReadPasswordAsync(client, target.Id);

        Assert.NotEqual(first, second);
        var afterSecond = await FindUserAsync(factory, TargetUsername);
        Assert.NotEqual(afterFirst.SecurityStamp, afterSecond.SecurityStamp);
        Assert.False(await RecoveryTestData.CheckPasswordAsync(factory.Services, TargetUsername, first));
        Assert.True(await RecoveryTestData.CheckPasswordAsync(factory.Services, TargetUsername, second));
        var entries = await RecoveryTestData.AuditEntriesAsync(factory.Services);
        Assert.Equal(2, entries.Count);
        Assert.All(entries, entry =>
        {
            Assert.Equal("UserPasswordReset", entry.Operation);
            Assert.Equal(target.Id, entry.EntityId);
            AssertResetChanges(entry.Changes, lockoutCleared: false);
        });
    }

    [Fact]
    public async Task A_deactivated_account_returns_400_account_inactive_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory, isActive: false, lockoutEnd: DateTimeOffset.UtcNow.AddHours(1), accessFailedCount: 5);
        var target = await FindUserAsync(factory, TargetUsername);
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostResetAsync(client, target.Id);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "ACCOUNT_INACTIVE", InactiveMessage);
        await AssertNothingWrittenAsync(factory, TargetUsername, snapshot, target.ConcurrencyStamp!);
        Assert.True(await RecoveryTestData.CheckPasswordAsync(factory.Services, TargetUsername, Password));
    }

    [Fact]
    public async Task The_administrators_own_account_returns_403_writes_nothing_and_ends_no_session()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);
        using var otherDevice = await SignInAdministratorAsync(factory);
        // Taken after the sign-ins, which themselves write the account.
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, AdminUsername);
        var admin = await FindUserAsync(factory, AdminUsername);

        var response = await PostResetAsync(client, admin.Id);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(
            response,
            "OWN_ACCOUNT_ACTION_FORBIDDEN",
            "Ovu radnju nad vašim nalogom može da izvrši drugi administrator.");
        await AssertNothingWrittenAsync(factory, AdminUsername, snapshot, admin.ConcurrencyStamp!);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await otherDevice.GetAsync("/api/users")).StatusCode);
    }

    [Fact]
    public async Task An_unknown_id_returns_404_user_not_found()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostResetAsync(client, "nepostojeci-id");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "USER_NOT_FOUND", "Korisnik nije pronađen.");
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Fact]
    public async Task Missing_or_invalid_antiforgery_token_returns_400_writes_nothing_and_ends_no_session()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory);
        using var userClient = factory.CreateHttpsClient();
        await SignInAsync(userClient, TargetUsername);
        var target = await FindUserAsync(factory, TargetUsername);
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var missing = await PostResetAsync(client, target.Id, includeToken: false);
        var invalid = await PostResetAsync(client, target.Id, token: "neispravan-token");

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await AssertNothingWrittenAsync(factory, TargetUsername, snapshot, target.ConcurrencyStamp!);
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("/api/auth/session")).StatusCode);
    }

    [Theory]
    [InlineData(RejectedWriter.Anonymous, HttpStatusCode.Unauthorized)]
    [InlineData(RejectedWriter.RestrictedAdministrator, HttpStatusCode.Forbidden)]
    [InlineData(RejectedWriter.Operator, HttpStatusCode.Forbidden)]
    public async Task Reset_is_rejected_by_the_administrator_policy(RejectedWriter writer, HttpStatusCode expected)
    {
        await using var factory = await CreateFactoryAsync();
        await RecoveryTestData.SeedUserAsync(factory.Services, "ogranicen", [UserRoles.Administrator], mustChangePassword: true);
        await RecoveryTestData.SeedUserAsync(factory.Services, "operater", [UserRoles.Operator]);
        await SeedTargetAsync(factory);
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

        var response = await PostResetAsync(client, target.Id);

        Assert.Equal(expected, response.StatusCode);
        AssertNoStore(response);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        await AssertNothingWrittenAsync(factory, TargetUsername, snapshot, target.ConcurrencyStamp!);
    }

    [Fact]
    public async Task Deactivated_acting_administrator_gets_401_writes_nothing_and_ends_no_session()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory);
        using var userClient = factory.CreateHttpsClient();
        await SignInAsync(userClient, TargetUsername);
        var target = await FindUserAsync(factory, TargetUsername);
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);
        var token = await GetTokenAsync(client);
        // Written directly: the security stamp stays the same, so only the in-transaction
        // re-check can notice the deactivation.
        await UpdateStoredUserAsync(factory, AdminUsername, user => user.IsActive = false);

        var response = await PostResetAsync(client, target.Id, token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        await AssertNothingWrittenAsync(factory, TargetUsername, snapshot, target.ConcurrencyStamp!);
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("/api/auth/session")).StatusCode);
    }

    [Fact]
    public async Task Acting_administrator_with_a_changed_security_stamp_gets_401_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory);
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

        var response = await PostResetAsync(client, target.Id, token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        await AssertNothingWrittenAsync(factory, TargetUsername, snapshot, target.ConcurrencyStamp!);
    }

    [Fact]
    public async Task Demoted_acting_administrator_gets_an_empty_403_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory);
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

        var response = await PostResetAsync(client, target.Id, token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        await AssertNothingWrittenAsync(factory, TargetUsername, snapshot, target.ConcurrencyStamp!);
    }

    [Fact]
    public async Task Exhausted_busy_retries_return_503_database_busy_commit_nothing_and_end_no_session()
    {
        await using var factory = await CreateFactoryAsync(busyTimeoutSeconds: 1);
        await SeedTargetAsync(factory);
        using var userClient = factory.CreateHttpsClient();
        await SignInAsync(userClient, TargetUsername);
        var target = await FindUserAsync(factory, TargetUsername);
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);
        var token = await GetTokenAsync(client);

        HttpResponseMessage response;
        await using (var writeLock = await AcquireWriteLockAsync(factory.DatabasePath))
        {
            response = await PostResetAsync(client, target.Id, token);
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
            entry => entry.Contains("UserPasswordResetTransaction exhausted its retry budget after 3 attempts", StringComparison.Ordinal));
        await AssertNothingWrittenAsync(factory, TargetUsername, snapshot, target.ConcurrencyStamp!);
        Assert.True(await RecoveryTestData.CheckPasswordAsync(factory.Services, TargetUsername, Password));
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("/api/auth/session")).StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Failed_audit_write_after_the_password_replacement_rolls_the_whole_reset_back(bool lockoutRunning)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory);
        // The session starts before the failures are recorded: a successful sign-in clears them.
        using var userClient = factory.CreateHttpsClient();
        await SignInAsync(userClient, TargetUsername);
        // Every field the reset writes starts with a different value (MustChangePassword is false).
        var lockoutEnd = lockoutRunning ? DateTimeOffset.UtcNow.AddHours(1) : (DateTimeOffset?)null;
        await UpdateStoredUserAsync(factory, TargetUsername, user =>
        {
            user.AccessFailedCount = 3;
            user.LockoutEnd = lockoutEnd;
        });
        var target = await FindUserAsync(factory, TargetUsername);
        Assert.False(target.MustChangePassword);
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, TargetUsername);
        await AuditWriteFailure.InstallAfterPasswordReplacementAsync(factory.DatabasePath, target.Id, target.PasswordHash!);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostResetAsync(client, target.Id);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        using (var body = await ReadJsonAsync(response))
        {
            Assert.Equal("UNEXPECTED_ERROR", body.RootElement.GetProperty("code").GetString());
            Assert.False(body.RootElement.TryGetProperty("temporaryPassword", out _));
        }

        Assert.True(AuditWriteFailure.WasLogged(factory.LoggerProvider), "The injected audit failure did not fire.");
        Assert.DoesNotContain(
            factory.LoggerProvider.Entries,
            entry => entry.Contains($"Password of user {target.Id} reset by administrator", StringComparison.Ordinal));
        await AssertNothingWrittenAsync(factory, TargetUsername, snapshot, target.ConcurrencyStamp!);
        if (lockoutRunning)
        {
            Assert.True((await FindUserAsync(factory, TargetUsername)).LockoutEnd > DateTimeOffset.UtcNow);
        }

        Assert.True(await RecoveryTestData.CheckPasswordAsync(factory.Services, TargetUsername, Password));
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("/api/auth/session")).StatusCode);
        if (!lockoutRunning)
        {
            // Last, because a successful sign-in clears the failed attempts checked above.
            using var other = factory.CreateHttpsClient();
            Assert.Equal(HttpStatusCode.OK, (await TrySignInAsync(other, TargetUsername, Password)).StatusCode);
        }
    }

    /// <summary>
    /// Facts only (confirmed by the user in Slice 09): <c>PasswordReplaced</c> and
    /// <c>SecurityStampRotated</c>, plus <c>LockoutCleared</c> only when a running lockout was cleared.
    /// </summary>
    internal static void AssertResetChanges(string changes, bool lockoutCleared)
    {
        using var document = JsonDocument.Parse(changes);
        var root = document.RootElement;
        string[] expected = lockoutCleared
            ? ["PasswordReplaced", "SecurityStampRotated", "LockoutCleared"]
            : ["PasswordReplaced", "SecurityStampRotated"];
        Assert.Equal(expected, root.EnumerateObject().Select(property => property.Name).ToArray());
        Assert.All(root.EnumerateObject(), property => Assert.Equal(JsonValueKind.True, property.Value.ValueKind));
    }

    private static void AssertGeneratedPasswordFormat(string password)
    {
        Assert.Equal(TemporaryPasswordGenerator.Length, password.Length);
        const string allowed = TemporaryPasswordGenerator.UpperCase + TemporaryPasswordGenerator.LowerCase
            + TemporaryPasswordGenerator.Digits + TemporaryPasswordGenerator.Specials;
        Assert.All(password, character => Assert.Contains(character, allowed));
        Assert.Contains(password, character => TemporaryPasswordGenerator.UpperCase.Contains(character));
        Assert.Contains(password, character => TemporaryPasswordGenerator.LowerCase.Contains(character));
        Assert.Contains(password, character => TemporaryPasswordGenerator.Digits.Contains(character));
        Assert.Contains(password, character => TemporaryPasswordGenerator.Specials.Contains(character));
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
        int accessFailedCount = 0,
        bool mustChangePassword = false) =>
        RecoveryTestData.SeedUserAsync(
            factory.Services,
            TargetUsername,
            [UserRoles.Operator],
            isActive: isActive,
            lockoutEnd: lockoutEnd,
            accessFailedCount: accessFailedCount,
            mustChangePassword: mustChangePassword,
            email: "zaboravni@firma.rs");

    private static async Task<string> ResetAndReadPasswordAsync(HttpClient client, string id)
    {
        var response = await PostResetAsync(client, id);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        return body.RootElement.GetProperty("temporaryPassword").GetString()!;
    }

    private static async Task<string[]> RolesAsync(AuthenticationWebApplicationFactory factory, string username)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByNameAsync(username);
        Assert.NotNull(user);
        return (await userManager.GetRolesAsync(user)).Order(StringComparer.Ordinal).ToArray();
    }

    private static async Task AssertApiErrorAsync(HttpResponseMessage response, string code, string message)
    {
        using var body = await ReadJsonAsync(response);
        Assert.Equal(code, body.RootElement.GetProperty("code").GetString());
        Assert.Equal(message, body.RootElement.GetProperty("message").GetString());
    }

    private static async Task<HttpResponseMessage> PostResetAsync(
        HttpClient client,
        string id,
        string? token = null,
        bool includeToken = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/users/{id}/password-reset");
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
