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

public sealed class UserReactivationTests
{
    private const string Password = RecoveryTestData.OriginalPassword;
    private const string AdminUsername = "admin";
    private const string SecondAdminUsername = "admin2";
    private const string TargetUsername = "povratnik";

    private const string AlreadyActiveMessage = "Nalog je već aktivan.";
    private const string LimitMessage = "Dostignut je najveći dozvoljeni broj aktivnih naloga.";

    public enum RejectedWriter
    {
        Anonymous,
        RestrictedAdministrator,
        Operator
    }

    [Fact]
    public async Task Reactivating_an_inactive_account_returns_200_with_the_user_and_a_new_temporary_password_and_writes_every_field()
    {
        await using var factory = await CreateFactoryAsync();
        // A lockout that is still running (the web host uses the system clock) and five failures.
        var lockoutEnd = DateTimeOffset.UtcNow.AddHours(1);
        await SeedTargetAsync(factory, lockoutEnd: lockoutEnd, accessFailedCount: 5);
        var before = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostReactivateAsync(client, before.Id);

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
        // The profile, the role, and the lockout setting are not changed by a reactivation.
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
        Assert.Equal("UserReactivated", entry.Operation);
        Assert.Equal(AuditEntityTypes.User, entry.EntityType);
        Assert.Equal(before.Id, entry.EntityId);
        Assert.Equal(TargetUsername, entry.EntityKey);
        AssertReactivationChanges(
            entry.Changes,
            wasLockedOut: true,
            previousLockoutEnd: lockoutEnd,
            previousAccessFailedCount: 5,
            previousMustChangePassword: false);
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
            logEntry => logEntry.Contains($"User {before.Id} reactivated by administrator {admin.Id}", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_previous_password_no_longer_signs_in_and_the_temporary_password_gives_a_restricted_session()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory);
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var temporaryPassword = await ReactivateAndReadPasswordAsync(client, target.Id);

        // The previous password fails exactly like a wrong password.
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
    public async Task Without_a_running_lockout_the_audit_entry_does_not_claim_that_one_was_cleared()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory, mustChangePassword: true);
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostReactivateAsync(client, target.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertReactivationChanges(
            Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services)).Changes,
            wasLockedOut: false,
            previousLockoutEnd: null,
            previousAccessFailedCount: 0,
            previousMustChangePassword: true);
    }

    [Fact]
    public async Task An_expired_lockout_is_removed_but_not_recorded_as_a_cleared_lockout()
    {
        await using var factory = await CreateFactoryAsync();
        var expired = DateTimeOffset.UtcNow.AddHours(-1);
        await SeedTargetAsync(factory, lockoutEnd: expired, accessFailedCount: 2);
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostReactivateAsync(client, target.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null((await FindUserAsync(factory, TargetUsername)).LockoutEnd);
        AssertReactivationChanges(
            Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services)).Changes,
            wasLockedOut: false,
            previousLockoutEnd: expired,
            previousAccessFailedCount: 2,
            previousMustChangePassword: false);
    }

    [Fact]
    public async Task Temporary_password_appears_in_no_log_entry_at_any_level()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory);
        var target = await FindUserAsync(factory, TargetUsername);
        using var adminClient = await SignInAdministratorAsync(factory);
        var temporaryPassword = await ReactivateAndReadPasswordAsync(adminClient, target.Id);
        using var userClient = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await TrySignInAsync(userClient, TargetUsername, temporaryPassword)).StatusCode);

        var records = factory.LoggerProvider.Records;
        Assert.Contains(records, record => record.Message.Contains("reactivated by administrator", StringComparison.Ordinal));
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
    public async Task Reads_show_the_account_as_active_and_the_active_count_rises_by_one()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory);
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);
        var countBefore = (await GetListAsync(client, "all")).GetProperty("activeAccountCount").GetInt32();

        Assert.Equal(HttpStatusCode.OK, (await PostReactivateAsync(client, target.Id)).StatusCode);

        var active = await GetListAsync(client, "active");
        Assert.Equal(countBefore + 1, active.GetProperty("activeAccountCount").GetInt32());
        Assert.Contains(target.Id, RowIds(active));
        Assert.DoesNotContain(target.Id, RowIds(await GetListAsync(client, "inactive")));
        using var detail = await ReadJsonAsync(await client.GetAsync($"/api/users/{target.Id}"));
        Assert.True(detail.RootElement.GetProperty("isActive").GetBoolean());
    }

    [Fact]
    public async Task An_active_account_returns_400_account_already_active_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        await RecoveryTestData.SeedUserAsync(factory.Services, "aktivan", [UserRoles.Operator]);
        var target = await FindUserAsync(factory, "aktivan");
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, "aktivan");
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostReactivateAsync(client, target.Id);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "ACCOUNT_ALREADY_ACTIVE", AlreadyActiveMessage);
        await AssertNothingWrittenAsync(factory, "aktivan", snapshot, target.ConcurrencyStamp!);
    }

    [Fact]
    public async Task The_administrators_own_account_is_already_active()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);
        // Taken after the sign-in, which itself writes the account.
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, AdminUsername);
        var admin = await FindUserAsync(factory, AdminUsername);

        var response = await PostReactivateAsync(client, admin.Id);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertApiErrorAsync(response, "ACCOUNT_ALREADY_ACTIVE", AlreadyActiveMessage);
        await AssertNothingWrittenAsync(factory, AdminUsername, snapshot, admin.ConcurrencyStamp!);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/users")).StatusCode);
    }

    [Fact]
    public async Task A_second_reactivation_returns_account_already_active_and_adds_no_second_audit_entry()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory);
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);
        var temporaryPassword = await ReactivateAndReadPasswordAsync(client, target.Id);

        var again = await PostReactivateAsync(client, target.Id);

        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
        await AssertApiErrorAsync(again, "ACCOUNT_ALREADY_ACTIVE", AlreadyActiveMessage);
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        // The password issued by the first reactivation stays valid.
        Assert.True(await RecoveryTestData.CheckPasswordAsync(factory.Services, TargetUsername, temporaryPassword));
    }

    [Fact]
    public async Task An_unknown_id_returns_404_user_not_found()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostReactivateAsync(client, "nepostojeci-id");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "USER_NOT_FOUND", "Korisnik nije pronađen.");
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Theory]
    [InlineData(4, HttpStatusCode.OK)]
    [InlineData(5, HttpStatusCode.OK)]
    [InlineData(6, HttpStatusCode.BadRequest)]
    [InlineData(7, HttpStatusCode.BadRequest)]
    public async Task Reactivation_is_rejected_while_six_or_more_accounts_are_active(int activeAccounts, HttpStatusCode expected)
    {
        await using var factory = await CreateFactoryAsync();
        // The administrator is the first active account; deactivated accounts do not count.
        for (var index = 1; index < activeAccounts; index++)
        {
            await RecoveryTestData.SeedUserAsync(factory.Services, $"aktivan{index}", [UserRoles.Operator]);
        }

        await RecoveryTestData.SeedUserAsync(factory.Services, "drugi-neaktivan", [UserRoles.Viewer], isActive: false);
        await SeedTargetAsync(factory);
        var target = await FindUserAsync(factory, TargetUsername);
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostReactivateAsync(client, target.Id);

        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.BadRequest)
        {
            await AssertApiErrorAsync(response, "ACTIVE_ACCOUNT_LIMIT_REACHED", LimitMessage);
            await AssertNothingWrittenAsync(factory, TargetUsername, snapshot, target.ConcurrencyStamp!);
            Assert.True(await RecoveryTestData.CheckPasswordAsync(factory.Services, TargetUsername, Password));
        }
        else
        {
            Assert.Equal(activeAccounts + 1, await CountActiveAccountsAsync(factory));
        }
    }

    [Fact]
    public async Task At_the_limit_an_active_account_still_reports_account_already_active_and_an_unknown_id_404()
    {
        await using var factory = await CreateFactoryAsync();
        for (var index = 1; index < ActiveAccountLimit.Maximum; index++)
        {
            await RecoveryTestData.SeedUserAsync(factory.Services, $"aktivan{index}", [UserRoles.Operator]);
        }

        var active = await FindUserAsync(factory, "aktivan1");
        using var client = await SignInAdministratorAsync(factory);

        var alreadyActive = await PostReactivateAsync(client, active.Id);
        var unknown = await PostReactivateAsync(client, "nepostojeci-id");

        await AssertApiErrorAsync(alreadyActive, "ACCOUNT_ALREADY_ACTIVE", AlreadyActiveMessage);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Fact]
    public async Task Two_reactivations_at_five_active_accounts_at_the_same_time_cannot_both_succeed()
    {
        await using var factory = await CreateFactoryAsync();
        for (var index = 1; index < ActiveAccountLimit.Maximum - 1; index++)
        {
            await RecoveryTestData.SeedUserAsync(factory.Services, $"aktivan{index}", [UserRoles.Operator]);
        }

        await SeedTargetAsync(factory);
        await RecoveryTestData.SeedUserAsync(factory.Services, "drugi-povratnik", [UserRoles.Viewer], isActive: false);
        Assert.Equal(ActiveAccountLimit.Maximum - 1, await CountActiveAccountsAsync(factory));
        var first = await FindUserAsync(factory, TargetUsername);
        var second = await FindUserAsync(factory, "drugi-povratnik");
        using var firstClient = await SignInAdministratorAsync(factory);
        using var secondClient = await SignInAdministratorAsync(factory);
        var firstToken = await GetTokenAsync(firstClient);
        var secondToken = await GetTokenAsync(secondClient);

        // Both requests pass their pre-transaction checks before either transaction begins.
        factory.TransactionBarrier.Arm(participantCount: 2);
        var responses = await Task.WhenAll(
            PostReactivateAsync(firstClient, first.Id, firstToken),
            PostReactivateAsync(secondClient, second.Id, secondToken));

        Assert.True(factory.TransactionBarrier.Released);
        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.BadRequest],
            responses.Select(response => response.StatusCode).Order());
        await AssertApiErrorAsync(
            responses.Single(response => response.StatusCode == HttpStatusCode.BadRequest),
            "ACTIVE_ACCOUNT_LIMIT_REACHED",
            LimitMessage);
        Assert.Equal(ActiveAccountLimit.Maximum, await CountActiveAccountsAsync(factory));
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Fact]
    public async Task Two_reactivations_of_one_account_at_the_same_time_produce_one_200_and_one_account_already_active()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory);
        var target = await FindUserAsync(factory, TargetUsername);
        using var firstClient = await SignInAdministratorAsync(factory);
        using var secondClient = await SignInAdministratorAsync(factory);
        var firstToken = await GetTokenAsync(firstClient);
        var secondToken = await GetTokenAsync(secondClient);

        factory.TransactionBarrier.Arm(participantCount: 2);
        var responses = await Task.WhenAll(
            PostReactivateAsync(firstClient, target.Id, firstToken),
            PostReactivateAsync(secondClient, target.Id, secondToken));

        Assert.True(factory.TransactionBarrier.Released);
        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.BadRequest],
            responses.Select(response => response.StatusCode).Order());
        await AssertApiErrorAsync(
            responses.Single(response => response.StatusCode == HttpStatusCode.BadRequest),
            "ACCOUNT_ALREADY_ACTIVE",
            AlreadyActiveMessage);
        // The stored password is the one the successful response returned.
        using var body = await ReadJsonAsync(responses.Single(response => response.StatusCode == HttpStatusCode.OK));
        var temporaryPassword = body.RootElement.GetProperty("temporaryPassword").GetString()!;
        Assert.True(await RecoveryTestData.CheckPasswordAsync(factory.Services, TargetUsername, temporaryPassword));
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Fact]
    public async Task Missing_or_invalid_antiforgery_token_returns_400_and_writes_nothing()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory);
        var target = await FindUserAsync(factory, TargetUsername);
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var missing = await PostReactivateAsync(client, target.Id, includeToken: false);
        var invalid = await PostReactivateAsync(client, target.Id, token: "neispravan-token");

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await AssertNothingWrittenAsync(factory, TargetUsername, snapshot, target.ConcurrencyStamp!);
    }

    [Theory]
    [InlineData(RejectedWriter.Anonymous, HttpStatusCode.Unauthorized)]
    [InlineData(RejectedWriter.RestrictedAdministrator, HttpStatusCode.Forbidden)]
    [InlineData(RejectedWriter.Operator, HttpStatusCode.Forbidden)]
    public async Task Reactivation_is_rejected_by_the_administrator_policy(RejectedWriter writer, HttpStatusCode expected)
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

        var response = await PostReactivateAsync(client, target.Id);

        Assert.Equal(expected, response.StatusCode);
        AssertNoStore(response);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        await AssertNothingWrittenAsync(factory, TargetUsername, snapshot, target.ConcurrencyStamp!);
    }

    [Fact]
    public async Task Deactivated_acting_administrator_gets_401_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedTargetAsync(factory);
        var target = await FindUserAsync(factory, TargetUsername);
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);
        var token = await GetTokenAsync(client);
        // Written directly: the security stamp stays the same, so only the in-transaction
        // re-check can notice the deactivation.
        await UpdateStoredUserAsync(factory, AdminUsername, user => user.IsActive = false);

        var response = await PostReactivateAsync(client, target.Id, token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        await AssertNothingWrittenAsync(factory, TargetUsername, snapshot, target.ConcurrencyStamp!);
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

        var response = await PostReactivateAsync(client, target.Id, token);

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

        var response = await PostReactivateAsync(client, target.Id, token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        await AssertNothingWrittenAsync(factory, TargetUsername, snapshot, target.ConcurrencyStamp!);
    }

    [Fact]
    public async Task Exhausted_busy_retries_return_503_database_busy_and_commit_nothing()
    {
        await using var factory = await CreateFactoryAsync(busyTimeoutSeconds: 1);
        await SeedTargetAsync(factory);
        var target = await FindUserAsync(factory, TargetUsername);
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);
        var token = await GetTokenAsync(client);

        HttpResponseMessage response;
        await using (var writeLock = await AcquireWriteLockAsync(factory.DatabasePath))
        {
            response = await PostReactivateAsync(client, target.Id, token);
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
            entry => entry.Contains("UserReactivationTransaction exhausted its retry budget after 3 attempts", StringComparison.Ordinal));
        await AssertNothingWrittenAsync(factory, TargetUsername, snapshot, target.ConcurrencyStamp!);
        Assert.True(await RecoveryTestData.CheckPasswordAsync(factory.Services, TargetUsername, Password));
    }

    [Fact]
    public async Task Failed_audit_write_after_the_password_replacement_rolls_the_whole_reactivation_back()
    {
        await using var factory = await CreateFactoryAsync();
        // Every field the reactivation writes starts with a different value.
        await SeedTargetAsync(factory, lockoutEnd: DateTimeOffset.UtcNow.AddHours(1), accessFailedCount: 3);
        var target = await FindUserAsync(factory, TargetUsername);
        Assert.False(target.IsActive);
        Assert.False(target.MustChangePassword);
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, TargetUsername);
        await AuditWriteFailure.InstallAfterPasswordReplacementAsync(factory.DatabasePath, target.Id, target.PasswordHash!);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostReactivateAsync(client, target.Id);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        using (var body = await ReadJsonAsync(response))
        {
            Assert.Equal("UNEXPECTED_ERROR", body.RootElement.GetProperty("code").GetString());
            Assert.False(body.RootElement.TryGetProperty("temporaryPassword", out _));
        }

        Assert.True(AuditWriteFailure.WasLogged(factory.LoggerProvider), "The injected audit failure did not fire.");
        Assert.DoesNotContain(
            factory.LoggerProvider.Entries,
            entry => entry.Contains($"User {target.Id} reactivated by administrator", StringComparison.Ordinal));
        await AssertNothingWrittenAsync(factory, TargetUsername, snapshot, target.ConcurrencyStamp!);
        var stored = await FindUserAsync(factory, TargetUsername);
        Assert.False(stored.IsActive);
        Assert.True(stored.LockoutEnd > DateTimeOffset.UtcNow);
        Assert.True(await RecoveryTestData.CheckPasswordAsync(factory.Services, TargetUsername, Password));
    }

    internal static void AssertReactivationChanges(
        string changes,
        bool wasLockedOut,
        DateTimeOffset? previousLockoutEnd,
        int previousAccessFailedCount,
        bool previousMustChangePassword)
    {
        using var document = JsonDocument.Parse(changes);
        var root = document.RootElement;
        // Exactly the field set of the administrator recovery entry (confirmed in Slice 08).
        Assert.Equal(
            ["IsActive", "LockedOut", "LockoutEnd", "AccessFailedCount", "MustChangePassword", "PasswordReplaced", "SecurityStampRotated"],
            root.EnumerateObject().Select(property => property.Name).ToArray());
        AssertOldNew(root.GetProperty("IsActive"), old => Assert.False(old.GetBoolean()), @new => Assert.True(@new.GetBoolean()));
        AssertOldNew(
            root.GetProperty("LockedOut"),
            old => Assert.Equal(wasLockedOut, old.GetBoolean()),
            @new => Assert.False(@new.GetBoolean()));
        AssertOldNew(
            root.GetProperty("LockoutEnd"),
            old =>
            {
                if (previousLockoutEnd is null)
                {
                    Assert.Equal(JsonValueKind.Null, old.ValueKind);
                }
                else
                {
                    Assert.Equal(previousLockoutEnd.Value, old.GetDateTimeOffset());
                }
            },
            @new => Assert.Equal(JsonValueKind.Null, @new.ValueKind));
        AssertOldNew(
            root.GetProperty("AccessFailedCount"),
            old => Assert.Equal(previousAccessFailedCount, old.GetInt32()),
            @new => Assert.Equal(0, @new.GetInt32()));
        AssertOldNew(
            root.GetProperty("MustChangePassword"),
            old => Assert.Equal(previousMustChangePassword, old.GetBoolean()),
            @new => Assert.True(@new.GetBoolean()));
        Assert.True(root.GetProperty("PasswordReplaced").GetBoolean());
        Assert.True(root.GetProperty("SecurityStampRotated").GetBoolean());
    }

    private static void AssertOldNew(JsonElement change, Action<JsonElement> assertOld, Action<JsonElement> assertNew)
    {
        Assert.Equal(["Old", "New"], change.EnumerateObject().Select(property => property.Name).ToArray());
        assertOld(change.GetProperty("Old"));
        assertNew(change.GetProperty("New"));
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
        DateTimeOffset? lockoutEnd = null,
        int accessFailedCount = 0,
        bool mustChangePassword = false) =>
        RecoveryTestData.SeedUserAsync(
            factory.Services,
            TargetUsername,
            [UserRoles.Operator],
            isActive: false,
            lockoutEnd: lockoutEnd,
            accessFailedCount: accessFailedCount,
            mustChangePassword: mustChangePassword,
            email: "povratnik@firma.rs");

    private static async Task<string> ReactivateAndReadPasswordAsync(HttpClient client, string id)
    {
        var response = await PostReactivateAsync(client, id);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        return body.RootElement.GetProperty("temporaryPassword").GetString()!;
    }

    private static async Task<JsonElement> GetListAsync(HttpClient client, string status)
    {
        var response = await client.GetAsync($"/api/users?status={status}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        return body.RootElement.Clone();
    }

    private static string[] RowIds(JsonElement list) =>
        list.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("id").GetString()!).ToArray();

    private static async Task<string[]> RolesAsync(AuthenticationWebApplicationFactory factory, string username)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByNameAsync(username);
        Assert.NotNull(user);
        return (await userManager.GetRolesAsync(user)).Order(StringComparer.Ordinal).ToArray();
    }

    private static async Task<int> CountActiveAccountsAsync(AuthenticationWebApplicationFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.CountAsync(user => user.IsActive);
    }

    private static async Task AssertApiErrorAsync(HttpResponseMessage response, string code, string message)
    {
        using var body = await ReadJsonAsync(response);
        Assert.Equal(code, body.RootElement.GetProperty("code").GetString());
        Assert.Equal(message, body.RootElement.GetProperty("message").GetString());
    }

    private static async Task<HttpResponseMessage> PostReactivateAsync(
        HttpClient client,
        string id,
        string? token = null,
        bool includeToken = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/users/{id}/reactivate");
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
