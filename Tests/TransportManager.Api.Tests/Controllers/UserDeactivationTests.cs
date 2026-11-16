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

public sealed class UserDeactivationTests
{
    private const string Password = "Privremena1!";
    private const string AdminUsername = "admin";
    private const string SecondAdminUsername = "admin2";
    private const string TargetUsername = "operater";

    private const string OwnAccountMessage = "Ovu radnju nad vašim nalogom može da izvrši drugi administrator.";

    public enum RejectedWriter
    {
        Anonymous,
        RestrictedAdministrator,
        Operator
    }

    [Fact]
    public async Task Deactivating_an_active_account_returns_200_rotates_the_stamp_and_adds_one_audit_entry_without_a_reason()
    {
        await using var factory = await CreateFactoryAsync();
        var before = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostDeactivateAsync(client, before.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        var stored = await FindUserAsync(factory, TargetUsername);
        using var body = await ReadJsonAsync(response);
        var user = body.RootElement;
        Assert.Equal(before.Id, user.GetProperty("id").GetString());
        Assert.Equal(TargetUsername, user.GetProperty("username").GetString());
        Assert.Equal(UserRoles.Operator, user.GetProperty("role").GetString());
        Assert.False(user.GetProperty("isActive").GetBoolean());
        Assert.False(user.TryGetProperty("securityStamp", out _));
        Assert.Equal(stored.ConcurrencyStamp, user.GetProperty("concurrencyStamp").GetString());

        Assert.False(stored.IsActive);
        Assert.NotEqual(before.SecurityStamp, stored.SecurityStamp);
        // Nothing else of the account changes: no roles, names, contact data, or password state.
        Assert.Equal([UserRoles.Operator], await RolesAsync(factory, TargetUsername));
        Assert.Equal(before.FirstName, stored.FirstName);
        Assert.Equal(before.LastName, stored.LastName);
        Assert.Equal(before.Email, stored.Email);
        Assert.Equal(before.PasswordHash, stored.PasswordHash);
        Assert.Equal(before.MustChangePassword, stored.MustChangePassword);
        Assert.Equal(before.LockoutEnd, stored.LockoutEnd);

        var admin = await FindUserAsync(factory, AdminUsername);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal(AuditActorTypes.SignedInUser, entry.ActorType);
        Assert.Equal(admin.Id, entry.ActorUserId);
        Assert.Equal(AdminUsername, entry.ActorName);
        Assert.Equal("UserDeactivated", entry.Operation);
        Assert.Equal(AuditEntityTypes.User, entry.EntityType);
        Assert.Equal(before.Id, entry.EntityId);
        Assert.Equal(TargetUsername, entry.EntityKey);
        AssertDeactivationChanges(entry.Changes);
        foreach (var secret in new[] { before.SecurityStamp!, stored.SecurityStamp!, before.ConcurrencyStamp!, stored.ConcurrencyStamp!, stored.PasswordHash! })
        {
            Assert.DoesNotContain(secret, entry.Changes, StringComparison.Ordinal);
        }

        Assert.Contains(
            factory.LoggerProvider.Entries,
            logEntry => logEntry.Contains($"User {before.Id} deactivated by administrator {admin.Id}", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_deactivated_users_next_request_gets_401_on_every_device_and_signing_in_fails_uniformly()
    {
        await using var factory = await CreateFactoryAsync();
        using var userClient = factory.CreateHttpsClient();
        await SignInAsync(userClient, TargetUsername);
        using var otherDevice = factory.CreateHttpsClient();
        await SignInAsync(otherDevice, TargetUsername);
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostDeactivateAsync(client, target.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await userClient.GetAsync("/api/auth/session")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await otherDevice.GetAsync("/api/application/access")).StatusCode);

        // The correct password of the deactivated account fails exactly like a wrong password.
        using var again = factory.CreateHttpsClient();
        var deactivated = await TrySignInAsync(again, TargetUsername, Password);
        using var wrong = factory.CreateHttpsClient();
        var wrongPassword = await TrySignInAsync(wrong, AdminUsername, "Pogresna1!");
        Assert.Equal(HttpStatusCode.Unauthorized, deactivated.StatusCode);
        Assert.Equal(wrongPassword.StatusCode, deactivated.StatusCode);
        var deactivatedBody = await deactivated.Content.ReadAsStringAsync();
        Assert.Equal(await wrongPassword.Content.ReadAsStringAsync(), deactivatedBody);
        using (var error = JsonDocument.Parse(deactivatedBody))
        {
            Assert.Equal("SIGN_IN_FAILED", error.RootElement.GetProperty("code").GetString());
        }

        // No session was established by the failed attempt.
        Assert.Equal(HttpStatusCode.Unauthorized, (await again.GetAsync("/api/auth/session")).StatusCode);

        // The acting administrator's own session is not affected.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/users")).StatusCode);
    }

    [Fact]
    public async Task The_deactivated_account_leaves_the_active_count_and_stays_under_inactive_all_and_its_own_read()
    {
        await using var factory = await CreateFactoryAsync();
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);
        var countBefore = (await GetListAsync(client, "active")).GetProperty("activeAccountCount").GetInt32();

        Assert.Equal(HttpStatusCode.OK, (await PostDeactivateAsync(client, target.Id)).StatusCode);

        var active = await GetListAsync(client, "active");
        Assert.Equal(countBefore - 1, active.GetProperty("activeAccountCount").GetInt32());
        Assert.DoesNotContain(target.Id, RowIds(active));
        var inactive = await GetListAsync(client, "inactive");
        Assert.Contains(target.Id, RowIds(inactive));
        Assert.Equal(countBefore - 1, inactive.GetProperty("activeAccountCount").GetInt32());
        Assert.Contains(target.Id, RowIds(await GetListAsync(client, "all")));

        var read = await client.GetAsync($"/api/users/{target.Id}");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        using var body = await ReadJsonAsync(read);
        Assert.Equal(TargetUsername, body.RootElement.GetProperty("username").GetString());
        Assert.False(body.RootElement.GetProperty("isActive").GetBoolean());
    }

    [Fact]
    public async Task An_inactive_account_returns_account_already_inactive_and_writes_nothing()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedUserAsync(factory, "neaktivan", [UserRoles.Viewer], isActive: false);
        var target = await FindUserAsync(factory, "neaktivan");
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostDeactivateAsync(client, target.Id);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "ACCOUNT_ALREADY_INACTIVE", "Nalog je već neaktivan.");
        await AssertNothingWrittenAsync(factory, target);
    }

    [Fact]
    public async Task Deactivating_twice_returns_account_already_inactive_the_second_time_with_a_single_audit_entry()
    {
        await using var factory = await CreateFactoryAsync();
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        Assert.Equal(HttpStatusCode.OK, (await PostDeactivateAsync(client, target.Id)).StatusCode);
        var afterFirst = await FindUserAsync(factory, TargetUsername);
        var second = await PostDeactivateAsync(client, target.Id);

        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
        await AssertApiErrorAsync(second, "ACCOUNT_ALREADY_INACTIVE", "Nalog je već neaktivan.");
        var stored = await FindUserAsync(factory, TargetUsername);
        Assert.Equal(afterFirst.SecurityStamp, stored.SecurityStamp);
        Assert.Equal(afterFirst.ConcurrencyStamp, stored.ConcurrencyStamp);
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Fact]
    public async Task The_administrators_own_account_returns_403_writes_nothing_and_ends_no_session()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);
        var admin = await FindUserAsync(factory, AdminUsername);

        var response = await PostDeactivateAsync(client, admin.Id);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "OWN_ACCOUNT_ACTION_FORBIDDEN", OwnAccountMessage);
        await AssertNothingWrittenAsync(factory, admin);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/users")).StatusCode);
    }

    [Fact]
    public async Task Unknown_id_returns_user_not_found_and_writes_nothing()
    {
        await using var factory = await CreateFactoryAsync();
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostDeactivateAsync(client, "nepostojeci-id");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "USER_NOT_FOUND", "Korisnik nije pronađen.");
        await AssertNothingWrittenAsync(factory, target);
    }

    [Fact]
    public async Task Another_active_administrator_can_be_deactivated_while_the_acting_one_remains()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedUserAsync(factory, SecondAdminUsername, [UserRoles.Administrator]);
        using var secondClient = factory.CreateHttpsClient();
        await SignInAsync(secondClient, SecondAdminUsername);
        var second = await FindUserAsync(factory, SecondAdminUsername);
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostDeactivateAsync(client, second.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False((await FindUserAsync(factory, SecondAdminUsername)).IsActive);
        Assert.Equal(1, await CountActiveAdministratorsAsync(factory));
        Assert.Equal(HttpStatusCode.Unauthorized, (await secondClient.GetAsync("/api/users")).StatusCode);
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Administrator,Viewer")]
    [InlineData("Operator,Viewer")]
    public async Task An_account_without_exactly_one_role_is_deactivated_with_its_roles_unchanged(string roleList)
    {
        await using var factory = await CreateFactoryAsync();
        var roles = roleList.Split(',', StringSplitOptions.RemoveEmptyEntries);
        await SeedUserAsync(factory, "neispravna", roles);
        var target = await FindUserAsync(factory, "neispravna");
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostDeactivateAsync(client, target.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("role").ValueKind);
        Assert.False((await FindUserAsync(factory, "neispravna")).IsActive);
        Assert.Equal(roles.Order(StringComparer.Ordinal).ToArray(), await RolesAsync(factory, "neispravna"));
        AssertDeactivationChanges(Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services)).Changes);
    }

    [Fact]
    public async Task Two_administrators_deactivating_each_other_at_the_same_time_cannot_both_succeed()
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
            PostDeactivateAsync(firstClient, second.Id, firstToken),
            PostDeactivateAsync(secondClient, first.Id, secondToken));

        Assert.True(factory.TransactionBarrier.Released);
        // The second transaction runs on the first one's committed data: its acting administrator
        // has been deactivated and their session revoked.
        Assert.Equal(
            new[] { HttpStatusCode.OK, HttpStatusCode.Unauthorized },
            responses.Select(response => response.StatusCode).Order().ToArray());
        Assert.Equal(1, await CountActiveAdministratorsAsync(factory));
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Fact]
    public async Task A_body_is_not_needed_and_an_unexpected_body_changes_nothing_about_the_result()
    {
        await using var factory = await CreateFactoryAsync();
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/users/{target.Id}/deactivate")
        {
            Content = JsonContent.Create(new { reason = "odlazak" })
        };
        request.Headers.Add("X-CSRF-TOKEN", await GetTokenAsync(client));

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        AssertDeactivationChanges(entry.Changes);
        Assert.DoesNotContain("odlazak", entry.Changes, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_or_invalid_antiforgery_token_returns_400_and_writes_nothing()
    {
        await using var factory = await CreateFactoryAsync();
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);

        var missing = await PostDeactivateAsync(client, target.Id, includeToken: false);
        var invalid = await PostDeactivateAsync(client, target.Id, token: "neispravan-token");

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await AssertNothingWrittenAsync(factory, target);
    }

    [Theory]
    [InlineData(RejectedWriter.Anonymous, HttpStatusCode.Unauthorized)]
    [InlineData(RejectedWriter.RestrictedAdministrator, HttpStatusCode.Forbidden)]
    [InlineData(RejectedWriter.Operator, HttpStatusCode.Forbidden)]
    public async Task Deactivation_is_rejected_by_the_administrator_policy(RejectedWriter writer, HttpStatusCode expected)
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

        var response = await PostDeactivateAsync(client, target.Id);

        Assert.Equal(expected, response.StatusCode);
        AssertNoStore(response);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        await AssertNothingWrittenAsync(factory, target);
    }

    [Fact]
    public async Task Deactivated_acting_administrator_gets_401_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        var target = await FindUserAsync(factory, TargetUsername);
        using var client = await SignInAdministratorAsync(factory);
        var token = await GetTokenAsync(client);
        // Written directly: the security stamp stays the same, so only the in-transaction
        // re-check can notice the deactivation.
        await UpdateStoredUserAsync(factory, AdminUsername, user => user.IsActive = false);

        var response = await PostDeactivateAsync(client, target.Id, token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        await AssertNothingWrittenAsync(factory, target);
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

        var response = await PostDeactivateAsync(client, target.Id, token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        await AssertNothingWrittenAsync(factory, target);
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

        var response = await PostDeactivateAsync(client, target.Id, token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        await AssertNothingWrittenAsync(factory, target);
    }

    [Fact]
    public async Task Exhausted_busy_retries_return_503_database_busy_commit_nothing_and_end_no_session()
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
            response = await PostDeactivateAsync(client, target.Id, token);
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
            entry => entry.Contains("UserDeactivationTransaction exhausted its retry budget after 3 attempts", StringComparison.Ordinal));
        await AssertNothingWrittenAsync(factory, target);
        Assert.Equal(HttpStatusCode.OK, (await userClient.GetAsync("/api/auth/session")).StatusCode);
    }

    private static void AssertDeactivationChanges(string changes)
    {
        using var document = JsonDocument.Parse(changes);
        var root = document.RootElement;
        // Exactly these keys: in particular no reason.
        Assert.Equal(["IsActive", "SecurityStampRotated"], root.EnumerateObject().Select(property => property.Name).ToArray());
        var isActive = root.GetProperty("IsActive");
        Assert.True(isActive.GetProperty("Old").GetBoolean());
        Assert.False(isActive.GetProperty("New").GetBoolean());
        Assert.True(root.GetProperty("SecurityStampRotated").GetBoolean());
    }

    /// <summary>The stored account, both stamps, and its activity are unchanged, and nothing was audited.</summary>
    private static async Task AssertNothingWrittenAsync(AuthenticationWebApplicationFactory factory, ApplicationUser expected)
    {
        var stored = await FindUserAsync(factory, expected.UserName!);
        Assert.Equal(expected.IsActive, stored.IsActive);
        Assert.Equal(expected.ConcurrencyStamp, stored.ConcurrencyStamp);
        Assert.Equal(expected.SecurityStamp, stored.SecurityStamp);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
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

    private static async Task AssertApiErrorAsync(HttpResponseMessage response, string code, string message)
    {
        using var body = await ReadJsonAsync(response);
        Assert.Equal(code, body.RootElement.GetProperty("code").GetString());
        Assert.Equal(message, body.RootElement.GetProperty("message").GetString());
    }

    private static async Task<HttpResponseMessage> PostDeactivateAsync(
        HttpClient client,
        string id,
        string? token = null,
        bool includeToken = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/users/{id}/deactivate");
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
