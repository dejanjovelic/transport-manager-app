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

public sealed class UserRoleChangeTests
{
    private const string Password = "Privremena1!";
    private const string AdminUsername = "admin";
    private const string SecondAdminUsername = "admin2";
    private const string TargetUsername = "operater";

    private const string RoleMessage = "Izabrana uloga nije ispravna.";
    private const string StampMessage = "Verzija naloga je obavezna.";
    private const string ConflictMessage = "Nalog je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.";
    private const string InactiveMessage = "Nalog je neaktivan. Da biste ga izmenili, ponovo ga aktivirajte.";
    private const string OwnAccountMessage = "Ovu radnju nad vašim nalogom može da izvrši drugi administrator.";

    public enum RejectedWriter
    {
        Anonymous,
        RestrictedAdministrator,
        Operator
    }

    [Fact]
    public async Task Valid_change_returns_200_with_exactly_the_requested_role_a_rotated_stamp_and_one_audit_entry()
    {
        await using var factory = await CreateFactoryAsync();
        var before = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PutRoleAsync(client, before.Id, Request(UserRoles.Viewer, before.ConcurrencyStamp));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        var stored = await FindUserAsync(factory, TargetUsername);
        using var body = await ReadJsonAsync(response);
        var user = body.RootElement;
        Assert.Equal(before.Id, user.GetProperty("id").GetString());
        Assert.Equal(TargetUsername, user.GetProperty("username").GetString());
        Assert.Equal(UserRoles.Viewer, user.GetProperty("role").GetString());
        Assert.True(user.GetProperty("isActive").GetBoolean());
        Assert.False(user.TryGetProperty("securityStamp", out _));
        var newStamp = user.GetProperty("concurrencyStamp").GetString();
        Assert.NotEqual(before.ConcurrencyStamp, newStamp);
        Assert.Equal(stored.ConcurrencyStamp, newStamp);

        Assert.Equal([UserRoles.Viewer], await RolesAsync(factory, TargetUsername));
        Assert.NotEqual(before.SecurityStamp, stored.SecurityStamp);
        // Nothing else of the account changes.
        Assert.Equal(before.FirstName, stored.FirstName);
        Assert.Equal(before.Email, stored.Email);
        Assert.Equal(before.MustChangePassword, stored.MustChangePassword);

        var admin = await FindUserAsync(factory, AdminUsername);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal(AuditActorTypes.SignedInUser, entry.ActorType);
        Assert.Equal(admin.Id, entry.ActorUserId);
        Assert.Equal(AdminUsername, entry.ActorName);
        Assert.Equal("UserRoleChanged", entry.Operation);
        Assert.Equal(AuditEntityTypes.User, entry.EntityType);
        Assert.Equal(before.Id, entry.EntityId);
        Assert.Equal(TargetUsername, entry.EntityKey);
        AssertRolesChange(entry.Changes, [UserRoles.Operator], [UserRoles.Viewer]);
        foreach (var secret in new[] { before.SecurityStamp!, stored.SecurityStamp!, before.ConcurrencyStamp!, stored.ConcurrencyStamp! })
        {
            Assert.DoesNotContain(secret, entry.Changes, StringComparison.Ordinal);
        }

        Assert.Contains(
            factory.LoggerProvider.Entries,
            logEntry => logEntry.Contains($"User {before.Id} role changed from", StringComparison.Ordinal)
                && logEntry.Contains($"by administrator {admin.Id}", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_affected_users_next_request_gets_401_and_after_signing_in_again_the_user_has_the_new_role()
    {
        await using var factory = await CreateFactoryAsync();
        using var userClient = factory.CreateHttpsClient();
        await SignInAsync(userClient, TargetUsername);
        using var otherDevice = factory.CreateHttpsClient();
        await SignInAsync(otherDevice, TargetUsername);
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PutRoleAsync(client, target.Id, Request(UserRoles.Viewer, target.ConcurrencyStamp));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // Every session of the user ends, on every device.
        Assert.Equal(HttpStatusCode.Unauthorized, (await userClient.GetAsync("/api/auth/session")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await otherDevice.GetAsync("/api/application/access")).StatusCode);

        using var again = factory.CreateHttpsClient();
        await SignInAsync(again, TargetUsername);
        var session = await again.GetFromJsonAsync<CurrentSessionDto>("/api/auth/session");
        Assert.Equal(UserRoles.Viewer, session!.Role);
        // The acting administrator's own session is not affected.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/users")).StatusCode);
    }

    [Fact]
    public async Task A_demoted_administrator_gets_401_on_the_next_request_and_403_from_the_policy_after_signing_in_again()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedUserAsync(factory, SecondAdminUsername, [UserRoles.Administrator]);
        using var demotedClient = factory.CreateHttpsClient();
        await SignInAsync(demotedClient, SecondAdminUsername);
        Assert.Equal(HttpStatusCode.OK, (await demotedClient.GetAsync("/api/users")).StatusCode);
        var second = await FindUserAsync(factory, SecondAdminUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PutRoleAsync(client, second.Id, Request(UserRoles.Operator, second.ConcurrencyStamp));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await demotedClient.GetAsync("/api/users")).StatusCode);
        using var again = factory.CreateHttpsClient();
        await SignInAsync(again, SecondAdminUsername);
        var forbidden = await again.GetAsync("/api/users");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Empty(await forbidden.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("Viewer,Administrator")]
    [InlineData("Operator,Viewer")]
    public async Task An_account_without_exactly_one_role_gets_exactly_the_requested_role(string roleList)
    {
        var roles = roleList.Split(',', StringSplitOptions.RemoveEmptyEntries);
        await using var factory = await CreateFactoryAsync();
        await SeedUserAsync(factory, "neispravan", roles);
        var target = await FindUserAsync(factory, "neispravan");
        using var client = await SignInAdministratorAsync(factory);
        var listed = await client.GetAsync($"/api/users/{target.Id}");
        using (var listedBody = await ReadJsonAsync(listed))
        {
            Assert.Equal(JsonValueKind.Null, listedBody.RootElement.GetProperty("role").ValueKind);
        }

        // An operator role is requested even where the account already has it among others.
        var response = await PutRoleAsync(client, target.Id, Request(UserRoles.Operator, target.ConcurrencyStamp));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(UserRoles.Operator, body.RootElement.GetProperty("role").GetString());
        Assert.Equal([UserRoles.Operator], await RolesAsync(factory, "neispravan"));
        Assert.NotEqual(target.SecurityStamp, (await FindUserAsync(factory, "neispravan")).SecurityStamp);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        AssertRolesChange(entry.Changes, roles.Order(StringComparer.Ordinal).ToArray(), [UserRoles.Operator]);
    }

    [Fact]
    public async Task Saving_the_same_single_role_with_a_current_stamp_is_a_no_op_that_ends_no_session()
    {
        await using var factory = await CreateFactoryAsync();
        using var userClient = factory.CreateHttpsClient();
        await SignInAsync(userClient, TargetUsername);
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        // Any letter case names the same role.
        var response = await PutRoleAsync(client, target.Id, Request("operator", target.ConcurrencyStamp));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(UserRoles.Operator, body.RootElement.GetProperty("role").GetString());
        Assert.Equal(target.ConcurrencyStamp, body.RootElement.GetProperty("concurrencyStamp").GetString());
        await AssertNothingWrittenAsync(factory, target, [UserRoles.Operator]);
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("/api/auth/session")).StatusCode);
        Assert.DoesNotContain(
            factory.LoggerProvider.Entries,
            entry => entry.Contains("role changed from", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(UserRoles.Viewer)]
    [InlineData(UserRoles.Operator)]
    public async Task A_stale_stamp_returns_409_also_for_the_same_role_and_writes_nothing(string role)
    {
        await using var factory = await CreateFactoryAsync();
        using var userClient = factory.CreateHttpsClient();
        await SignInAsync(userClient, TargetUsername);
        var read = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);
        await ChangeStoredStampAsync(factory, TargetUsername);
        var current = await FindUserAsync(factory, TargetUsername);
        Assert.NotEqual(read.ConcurrencyStamp, current.ConcurrencyStamp);

        var response = await PutRoleAsync(client, read.Id, Request(role, read.ConcurrencyStamp));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "USER_VERSION_CONFLICT", ConflictMessage);
        await AssertNothingWrittenAsync(factory, current, [UserRoles.Operator]);
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("/api/auth/session")).StatusCode);
    }

    [Fact]
    public async Task Unknown_id_returns_user_not_found_and_writes_nothing()
    {
        await using var factory = await CreateFactoryAsync();
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PutRoleAsync(client, Guid.NewGuid().ToString(), Request(UserRoles.Viewer, target.ConcurrencyStamp));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "USER_NOT_FOUND", "Korisnik nije pronađen.");
        await AssertNothingWrittenAsync(factory, target, [UserRoles.Operator]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_administrators_own_account_returns_403_before_the_stamp_check_and_writes_nothing(bool currentStamp)
    {
        await using var factory = await CreateFactoryAsync();
        // Another active administrator exists, so only the own-account rule can reject this.
        await SeedUserAsync(factory, SecondAdminUsername, [UserRoles.Administrator]);
        var admin = await FindUserAsync(factory, AdminUsername);
        using var client = await SignInAdministratorAsync(factory);
        admin = await FindUserAsync(factory, AdminUsername);

        var response = await PutRoleAsync(
            client,
            admin.Id,
            Request(UserRoles.Operator, currentStamp ? admin.ConcurrencyStamp : "zastarela-verzija"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "OWN_ACCOUNT_ACTION_FORBIDDEN", OwnAccountMessage);
        await AssertNothingWrittenAsync(factory, admin, [UserRoles.Administrator]);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/users")).StatusCode);
    }

    [Fact]
    public async Task Deactivated_account_with_a_current_stamp_returns_account_inactive_and_writes_nothing()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedUserAsync(factory, "neaktivan", [UserRoles.Operator], isActive: false);
        var target = await FindUserAsync(factory, "neaktivan");
        using var client = await SignInAdministratorAsync(factory);

        var response = await PutRoleAsync(client, target.Id, Request(UserRoles.Viewer, target.ConcurrencyStamp));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "ACCOUNT_INACTIVE", InactiveMessage);
        await AssertNothingWrittenAsync(factory, target, [UserRoles.Operator]);
    }

    [Fact]
    public async Task Deactivated_account_with_a_stale_stamp_returns_409_first()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedUserAsync(factory, "neaktivan", [UserRoles.Operator], isActive: false);
        var target = await FindUserAsync(factory, "neaktivan");
        using var client = await SignInAdministratorAsync(factory);

        var response = await PutRoleAsync(client, target.Id, Request(UserRoles.Viewer, "zastarela-verzija"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertApiErrorAsync(response, "USER_VERSION_CONFLICT", ConflictMessage);
        await AssertNothingWrittenAsync(factory, target, [UserRoles.Operator]);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Another_active_administrator_can_be_demoted_while_the_acting_one_remains(
        bool locked,
        bool mustChangePassword)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedUserAsync(factory, SecondAdminUsername, [UserRoles.Administrator], mustChangePassword: mustChangePassword);
        if (locked)
        {
            await UpdateStoredUserAsync(
                factory,
                SecondAdminUsername,
                user => user.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(15));
        }

        var second = await FindUserAsync(factory, SecondAdminUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PutRoleAsync(client, second.Id, Request(UserRoles.Viewer, second.ConcurrencyStamp));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([UserRoles.Viewer], await RolesAsync(factory, SecondAdminUsername));
        Assert.Equal(1, await CountActiveAdministratorsAsync(factory));
    }

    [Fact]
    public async Task An_operator_can_be_promoted_to_administrator()
    {
        await using var factory = await CreateFactoryAsync();
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PutRoleAsync(client, target.Id, Request(UserRoles.Administrator, target.ConcurrencyStamp));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([UserRoles.Administrator], await RolesAsync(factory, TargetUsername));
        Assert.Equal(2, await CountActiveAdministratorsAsync(factory));
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        AssertRolesChange(entry.Changes, [UserRoles.Operator], [UserRoles.Administrator]);
    }

    [Fact]
    public async Task Two_administrators_demoting_each_other_at_the_same_time_cannot_both_succeed()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedUserAsync(factory, SecondAdminUsername, [UserRoles.Administrator]);
        using var firstClient = await SignInAdministratorAsync(factory);
        using var secondClient = factory.CreateHttpsClient();
        await SignInAsync(secondClient, SecondAdminUsername);
        var first = await FindUserAsync(factory, AdminUsername);
        var second = await FindUserAsync(factory, SecondAdminUsername);
        var firstToken = await GetTokenAsync(firstClient);
        var secondToken = await GetTokenAsync(secondClient);

        // Both requests pass their pre-transaction checks before either transaction begins.
        factory.TransactionBarrier.Arm(participantCount: 2);
        var responses = await Task.WhenAll(
            PutRoleAsync(firstClient, second.Id, Request(UserRoles.Operator, second.ConcurrencyStamp), firstToken),
            PutRoleAsync(secondClient, first.Id, Request(UserRoles.Operator, first.ConcurrencyStamp), secondToken));

        Assert.True(factory.TransactionBarrier.Released);
        // The second transaction runs on the first one's committed data: its acting administrator
        // has been demoted and their session revoked.
        Assert.Equal(
            new[] { HttpStatusCode.OK, HttpStatusCode.Unauthorized },
            responses.Select(response => response.StatusCode).Order().ToArray());
        Assert.Equal(1, await CountActiveAdministratorsAsync(factory));
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Theory]
    [InlineData("Vozac")]
    [InlineData("Administrator,Operator")]
    [InlineData("1")]
    [InlineData("   ")]
    [InlineData("")]
    [InlineData(null)]
    public async Task An_invalid_role_returns_the_validation_problem_under_role_and_writes_nothing(string? role)
    {
        await using var factory = await CreateFactoryAsync();
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PutRoleAsync(client, target.Id, Request(role, target.ConcurrencyStamp));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        var errors = await ReadValidationErrorsAsync(response);
        Assert.Equal(["role"], errors.Keys.ToArray());
        Assert.Equal([RoleMessage], errors["role"]);
        await AssertNothingWrittenAsync(factory, target, [UserRoles.Operator]);
    }

    [Fact]
    public async Task Missing_fields_are_reported_at_once_under_their_camel_case_keys()
    {
        await using var factory = await CreateFactoryAsync();
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var missing = await PutRoleAsync(client, target.Id, new Dictionary<string, object?>());
        var blankStamp = await PutRoleAsync(client, target.Id, Request(UserRoles.Viewer, "  "));

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        var errors = await ReadValidationErrorsAsync(missing);
        Assert.Equal(["concurrencyStamp", "role"], errors.Keys.ToArray());
        Assert.Equal([StampMessage], errors["concurrencyStamp"]);
        Assert.Equal([RoleMessage], errors["role"]);
        Assert.Equal(HttpStatusCode.BadRequest, blankStamp.StatusCode);
        var stampErrors = await ReadValidationErrorsAsync(blankStamp);
        Assert.Equal(["concurrencyStamp"], stampErrors.Keys.ToArray());
        Assert.Equal([StampMessage], stampErrors["concurrencyStamp"]);
        await AssertNothingWrittenAsync(factory, target, [UserRoles.Operator]);
    }

    [Fact]
    public async Task Missing_or_invalid_antiforgery_token_returns_400_and_writes_nothing()
    {
        await using var factory = await CreateFactoryAsync();
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var missing = await PutRoleAsync(client, target.Id, Request(UserRoles.Viewer, target.ConcurrencyStamp), includeToken: false);
        var invalid = await PutRoleAsync(client, target.Id, Request(UserRoles.Viewer, target.ConcurrencyStamp), token: "neispravan-token");

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await AssertNothingWrittenAsync(factory, target, [UserRoles.Operator]);
    }

    [Theory]
    [InlineData(RejectedWriter.Anonymous, HttpStatusCode.Unauthorized)]
    [InlineData(RejectedWriter.RestrictedAdministrator, HttpStatusCode.Forbidden)]
    [InlineData(RejectedWriter.Operator, HttpStatusCode.Forbidden)]
    public async Task Role_change_is_rejected_by_the_administrator_policy(RejectedWriter writer, HttpStatusCode expected)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedUserAsync(factory, "ogranicen", [UserRoles.Administrator], mustChangePassword: true);
        await SeedUserAsync(factory, "posmatrac", [UserRoles.Viewer]);
        var target = await FindUserAsync(factory, "posmatrac");
        using var client = factory.CreateHttpsClient();
        switch (writer)
        {
            case RejectedWriter.RestrictedAdministrator:
                await SignInAsync(client, "ogranicen");
                break;
            case RejectedWriter.Operator:
                await SignInAsync(client, TargetUsername);
                break;
        }

        var response = await PutRoleAsync(client, target.Id, Request(UserRoles.Administrator, target.ConcurrencyStamp));

        Assert.Equal(expected, response.StatusCode);
        AssertNoStore(response);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        await AssertNothingWrittenAsync(factory, target, [UserRoles.Viewer]);
    }

    [Fact]
    public async Task Deactivated_acting_administrator_gets_401_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);
        // Written directly: the security stamp stays the same, so only the in-transaction
        // re-check can notice the deactivation.
        await UpdateStoredUserAsync(factory, AdminUsername, user => user.IsActive = false);

        var response = await PutRoleAsync(client, target.Id, Request(UserRoles.Viewer, target.ConcurrencyStamp));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        await AssertNothingWrittenAsync(factory, target, [UserRoles.Operator]);
    }

    [Fact]
    public async Task Acting_administrator_with_a_changed_security_stamp_gets_401_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);
        var token = await GetTokenAsync(client);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = await userManager.FindByNameAsync(AdminUsername);
            Assert.True((await userManager.UpdateSecurityStampAsync(admin!)).Succeeded);
        }

        var response = await PutRoleAsync(client, target.Id, Request(UserRoles.Viewer, target.ConcurrencyStamp), token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        await AssertNothingWrittenAsync(factory, target, [UserRoles.Operator]);
    }

    [Fact]
    public async Task Demoted_acting_administrator_gets_an_empty_403_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        var target = await FindUserAsync(factory, TargetUsername);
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

        var response = await PutRoleAsync(client, target.Id, Request(UserRoles.Viewer, target.ConcurrencyStamp), token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        await AssertNothingWrittenAsync(factory, target, [UserRoles.Operator]);
    }

    [Fact]
    public async Task Exhausted_busy_retries_return_503_database_busy_and_commit_nothing()
    {
        await using var factory = await CreateFactoryAsync(busyTimeoutSeconds: 1);
        using var userClient = factory.CreateHttpsClient();
        await SignInAsync(userClient, TargetUsername);
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);
        var token = await GetTokenAsync(client);

        HttpResponseMessage response;
        await using (var writeLock = await AcquireWriteLockAsync(factory.DatabasePath))
        {
            response = await PutRoleAsync(client, target.Id, Request(UserRoles.Viewer, target.ConcurrencyStamp), token);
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
            entry => entry.Contains("UserRoleChangeTransaction exhausted its retry budget after 3 attempts", StringComparison.Ordinal));
        await AssertNothingWrittenAsync(factory, target, [UserRoles.Operator]);
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("/api/auth/session")).StatusCode);
    }

    private static Dictionary<string, object?> Request(string? role, string? concurrencyStamp) => new()
    {
        ["role"] = role,
        ["concurrencyStamp"] = concurrencyStamp
    };

    private static void AssertRolesChange(string changes, string[] old, string[] @new)
    {
        using var document = JsonDocument.Parse(changes);
        var root = document.RootElement;
        Assert.Equal(["Roles", "SecurityStampRotated"], root.EnumerateObject().Select(property => property.Name).ToArray());
        var roles = root.GetProperty("Roles");
        Assert.Equal(old, roles.GetProperty("Old").EnumerateArray().Select(role => role.GetString()!).ToArray());
        Assert.Equal(@new, roles.GetProperty("New").EnumerateArray().Select(role => role.GetString()!).ToArray());
        Assert.True(root.GetProperty("SecurityStampRotated").GetBoolean());
    }

    /// <summary>
    /// The stored roles, both stamps, and every other field equal <paramref name="expected"/>, and
    /// nothing was audited.
    /// </summary>
    private static async Task AssertNothingWrittenAsync(
        AuthenticationWebApplicationFactory factory,
        ApplicationUser expected,
        string[] expectedRoles)
    {
        var stored = await FindUserAsync(factory, expected.UserName!);
        Assert.Equal(expectedRoles, await RolesAsync(factory, expected.UserName!));
        Assert.Equal(expected.ConcurrencyStamp, stored.ConcurrencyStamp);
        Assert.Equal(expected.SecurityStamp, stored.SecurityStamp);
        Assert.Equal(expected.IsActive, stored.IsActive);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    private static async Task<string[]> RolesAsync(AuthenticationWebApplicationFactory factory, string username)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByNameAsync(username);
        Assert.NotNull(user);
        return (await userManager.GetRolesAsync(user)).Order(StringComparer.Ordinal).ToArray();
    }

    private static async Task<int> CountActiveAdministratorsAsync(AuthenticationWebApplicationFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var count = 0;
        foreach (var user in await userManager.Users.AsNoTracking().ToListAsync())
        {
            var roles = await userManager.GetRolesAsync(user);
            if (user.IsActive && roles.Count == 1 && roles[0] == UserRoles.Administrator)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Any write through the user manager gives the account a new version.</summary>
    private static async Task ChangeStoredStampAsync(AuthenticationWebApplicationFactory factory, string username)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByNameAsync(username);
        Assert.NotNull(user);
        user.FirstName = "Izmenjeno";
        Assert.True((await userManager.UpdateAsync(user)).Succeeded);
    }

    private static async Task AssertApiErrorAsync(HttpResponseMessage response, string code, string message)
    {
        using var body = await ReadJsonAsync(response);
        Assert.Equal(code, body.RootElement.GetProperty("code").GetString());
        Assert.Equal(message, body.RootElement.GetProperty("message").GetString());
    }

    private static async Task<Dictionary<string, string[]>> ReadValidationErrorsAsync(HttpResponseMessage response)
    {
        using var body = await ReadJsonAsync(response);
        return body.RootElement.GetProperty("errors").EnumerateObject()
            .OrderBy(property => property.Name, StringComparer.Ordinal)
            .ToDictionary(
                property => property.Name,
                property => property.Value.EnumerateArray().Select(message => message.GetString()!).ToArray());
    }

    private static async Task<HttpResponseMessage> PutRoleAsync(
        HttpClient client,
        string id,
        Dictionary<string, object?> body,
        string? token = null,
        bool includeToken = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/users/{id}/role")
        {
            Content = JsonContent.Create(body)
        };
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
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
                // The production seed normally creates the roles on start; they are ensured here
                // so that the tests do not depend on it.
                foreach (var role in new[] { UserRoles.Administrator, UserRoles.Operator, UserRoles.Viewer })
                {
                    if (!await roleManager.RoleExistsAsync(role))
                    {
                        Assert.True((await roleManager.CreateAsync(new IdentityRole(role))).Succeeded);
                    }
                }
            }

            await SeedUserAsync(factory, AdminUsername, [UserRoles.Administrator]);
            await SeedUserAsync(factory, TargetUsername, [UserRoles.Operator], email: "operater@firma.rs");
            return factory;
        }
        catch
        {
            // The caller never receives the factory, so a failed setup must not leave its database behind.
            await factory.DisposeAsync();
            throw;
        }
    }

    private static async Task SeedUserAsync(
        AuthenticationWebApplicationFactory factory,
        string username,
        string[] roles,
        bool isActive = true,
        bool mustChangePassword = false,
        string? email = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = username,
            FirstName = "Ime",
            LastName = "Prezime-" + username,
            Email = email,
            IsActive = isActive,
            MustChangePassword = mustChangePassword
        };
        Assert.True((await userManager.CreateAsync(user, Password)).Succeeded);
        foreach (var role in roles)
        {
            Assert.True((await userManager.AddToRoleAsync(user, role)).Succeeded);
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

    private static async Task SignInAsync(HttpClient client, string username, string password = Password)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-in")
        {
            Content = JsonContent.Create(new SignInRequestDto { Username = username, Password = password })
        };
        request.Headers.Add("X-CSRF-TOKEN", await GetTokenAsync(client));
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request)).StatusCode);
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
