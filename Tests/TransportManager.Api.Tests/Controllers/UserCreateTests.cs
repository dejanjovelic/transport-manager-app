using System.Net;
using System.Net.Http.Json;
using System.Text;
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

public sealed class UserCreateTests
{
    private const string Password = "Privremena1!";
    private const string AdminUsername = "admin";
    private const string NewUsername = "novi.korisnik";

    private const string UsernameMessage =
        "Korisničko ime mora imati od 3 do 50 karaktera i može sadržati samo slova a-z i A-Z, cifre i znakove - . _ @ +.";
    private const string FirstNameMessage = "Ime je obavezno i može imati najviše 100 karaktera.";
    private const string LastNameMessage = "Prezime je obavezno i može imati najviše 100 karaktera.";
    private const string EmailMessage = "E-pošta nije u ispravnom formatu ili je duža od 256 karaktera.";
    private const string PhoneMessage = "Broj telefona može imati najviše 32 karaktera.";
    private const string RoleMessage = "Izabrana uloga nije ispravna.";

    public enum RejectedReader
    {
        Anonymous,
        RestrictedAdministrator,
        Operator
    }

    public enum TakenUsername
    {
        SameCase,
        DifferentCase,
        DeactivatedAccount
    }

    [Fact]
    public async Task Get_user_returns_the_account_with_its_concurrency_stamp_and_never_the_security_stamp()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedUserAsync(factory, "operater", [UserRoles.Operator], email: "o@firma.rs", phoneNumber: "011 123");
        var stored = await FindUserAsync(factory, "operater");
        using var client = await SignInAdministratorAsync(factory);

        var response = await client.GetAsync($"/api/users/{stored.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        var text = await response.Content.ReadAsStringAsync();
        using var body = JsonDocument.Parse(text);
        var user = body.RootElement;
        Assert.Equal(stored.Id, user.GetProperty("id").GetString());
        Assert.Equal("operater", user.GetProperty("username").GetString());
        Assert.Equal("Ime", user.GetProperty("firstName").GetString());
        Assert.Equal("Prezime-operater", user.GetProperty("lastName").GetString());
        Assert.Equal(UserRoles.Operator, user.GetProperty("role").GetString());
        Assert.True(user.GetProperty("isActive").GetBoolean());
        Assert.Equal("o@firma.rs", user.GetProperty("email").GetString());
        Assert.Equal("011 123", user.GetProperty("phoneNumber").GetString());
        Assert.False(user.GetProperty("isLockedOut").GetBoolean());
        Assert.False(user.GetProperty("mustChangePassword").GetBoolean());
        Assert.Equal(stored.ConcurrencyStamp, user.GetProperty("concurrencyStamp").GetString());
        Assert.False(user.TryGetProperty("securityStamp", out _));
        Assert.DoesNotContain(stored.SecurityStamp!, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Get_unknown_user_returns_user_not_found()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);

        var response = await client.GetAsync($"/api/users/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "USER_NOT_FOUND", "Korisnik nije pronađen.");
    }

    [Theory]
    [InlineData(RejectedReader.Anonymous, HttpStatusCode.Unauthorized)]
    [InlineData(RejectedReader.RestrictedAdministrator, HttpStatusCode.Forbidden)]
    [InlineData(RejectedReader.Operator, HttpStatusCode.Forbidden)]
    public async Task Get_user_is_rejected_by_the_administrator_policy(RejectedReader reader, HttpStatusCode expected)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedUserAsync(factory, "ogranicen", [UserRoles.Administrator], mustChangePassword: true);
        await SeedUserAsync(factory, "operater", [UserRoles.Operator]);
        var admin = await FindUserAsync(factory, AdminUsername);
        using var client = factory.CreateHttpsClient();
        switch (reader)
        {
            case RejectedReader.RestrictedAdministrator:
                await SignInAsync(client, "ogranicen");
                break;
            case RejectedReader.Operator:
                await SignInAsync(client, "operater");
                break;
        }

        var response = await client.GetAsync($"/api/users/{admin.Id}");

        Assert.Equal(expected, response.StatusCode);
        AssertNoStore(response);
        Assert.Empty(await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Valid_create_returns_201_with_user_password_and_a_location_that_resolves()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostCreateAsync(client, ValidRequest());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        AssertNoStore(response);
        using var body = await ReadJsonAsync(response);
        var user = body.RootElement.GetProperty("user");
        var temporaryPassword = body.RootElement.GetProperty("temporaryPassword").GetString();
        Assert.Equal(TemporaryPasswordGenerator.Length, temporaryPassword?.Length);
        Assert.Equal(NewUsername, user.GetProperty("username").GetString());
        Assert.Equal(UserRoles.Operator, user.GetProperty("role").GetString());
        Assert.True(user.GetProperty("isActive").GetBoolean());
        Assert.True(user.GetProperty("mustChangePassword").GetBoolean());
        Assert.False(user.TryGetProperty("securityStamp", out _));

        var stored = await FindUserAsync(factory, NewUsername);
        Assert.Equal(stored.Id, user.GetProperty("id").GetString());
        Assert.Equal(stored.ConcurrencyStamp, user.GetProperty("concurrencyStamp").GetString());

        var location = response.Headers.Location;
        Assert.NotNull(location);
        Assert.EndsWith($"/api/users/{stored.Id}", location.ToString(), StringComparison.Ordinal);
        var read = await client.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        using var readBody = await ReadJsonAsync(read);
        Assert.Equal(user.ToString(), readBody.RootElement.ToString());
    }

    [Fact]
    public async Task Created_account_is_active_with_exactly_the_role_a_pending_password_change_and_normalized_values()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);
        var request = new Dictionary<string, object?>
        {
            ["username"] = "  " + NewUsername + " ",
            ["firstName"] = "  Đorđe ",
            ["lastName"] = " Šćekić  ",
            ["email"] = "  djordje@firma.rs ",
            ["phoneNumber"] = "  064   123\t 4567 ",
            ["role"] = "viewer"
        };

        var response = await PostCreateAsync(client, request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var snapshot = await RecoveryTestData.SnapshotAsync(factory.Services, NewUsername);
        Assert.Equal("Đorđe", snapshot.FirstName);
        Assert.Equal("Šćekić", snapshot.LastName);
        Assert.Equal("djordje@firma.rs", snapshot.Email);
        Assert.True(snapshot.IsActive);
        Assert.True(snapshot.MustChangePassword);
        Assert.Equal(UserRoles.Viewer, snapshot.Roles);
        Assert.Equal("064 123 4567", (await FindUserAsync(factory, NewUsername)).PhoneNumber);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("   ", " \t ")]
    public async Task Blank_email_and_phone_are_stored_as_null(string? email, string? phoneNumber)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);
        var request = ValidRequest();
        request["email"] = email;
        request["phoneNumber"] = phoneNumber;

        var response = await PostCreateAsync(client, request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var stored = await FindUserAsync(factory, NewUsername);
        Assert.Null(stored.Email);
        Assert.Null(stored.PhoneNumber);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("user").GetProperty("email").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("user").GetProperty("phoneNumber").ValueKind);
    }

    [Fact]
    public async Task Temporary_password_signs_the_new_user_in_to_a_restricted_session()
    {
        await using var factory = await CreateFactoryAsync();
        using var adminClient = await SignInAdministratorAsync(factory);
        var temporaryPassword = await CreateAndReadPasswordAsync(adminClient);

        using var userClient = factory.CreateHttpsClient();
        await SignInAsync(userClient, NewUsername, temporaryPassword);

        var session = await userClient.GetFromJsonAsync<JsonElement>("/api/auth/session");
        Assert.True(session.GetProperty("requiresPasswordChange").GetBoolean());
        // A restricted session has no access to normal endpoints.
        Assert.Equal(HttpStatusCode.Forbidden, (await userClient.GetAsync("/api/application/access")).StatusCode);
    }

    [Fact]
    public async Task Temporary_password_appears_in_no_log_entry_at_any_level_and_not_in_the_audit_entry()
    {
        await using var factory = await CreateFactoryAsync();
        using var adminClient = await SignInAdministratorAsync(factory);
        var temporaryPassword = await CreateAndReadPasswordAsync(adminClient);
        using var userClient = factory.CreateHttpsClient();
        await SignInAsync(userClient, NewUsername, temporaryPassword);

        var records = factory.LoggerProvider.Records;
        Assert.Contains(records, record => record.Message.Contains("created by administrator", StringComparison.Ordinal));
        // Trace-level framework entries are captured too, so this covers every level.
        Assert.Contains(records, record => record.Level == Microsoft.Extensions.Logging.LogLevel.Trace
            || record.Level == Microsoft.Extensions.Logging.LogLevel.Debug);
        Assert.All(records, record =>
        {
            Assert.DoesNotContain(temporaryPassword, record.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(temporaryPassword, record.Exception?.ToString() ?? string.Empty, StringComparison.Ordinal);
        });

        var audit = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.DoesNotContain(temporaryPassword, audit.Changes, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Successful_create_adds_exactly_one_audit_entry_for_the_acting_administrator()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);
        var admin = await FindUserAsync(factory, AdminUsername);

        var response = await PostCreateAsync(client, ValidRequest());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await FindUserAsync(factory, NewUsername);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal(AuditActorTypes.SignedInUser, entry.ActorType);
        Assert.Equal(admin.Id, entry.ActorUserId);
        Assert.Equal(AdminUsername, entry.ActorName);
        Assert.Equal(AuditOperations.UserCreated, entry.Operation);
        Assert.Equal(AuditEntityTypes.User, entry.EntityType);
        Assert.Equal(created.Id, entry.EntityId);
        Assert.Equal(NewUsername, entry.EntityKey);
        Assert.Equal(factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime, entry.OccurredAtUtc, TimeSpan.FromMinutes(1));

        using var changes = JsonDocument.Parse(entry.Changes);
        var root = changes.RootElement;
        AssertCreated(root, "Username", NewUsername);
        AssertCreated(root, "FirstName", "Marko");
        AssertCreated(root, "LastName", "Marković");
        AssertCreated(root, "Email", "marko@firma.rs");
        AssertCreated(root, "PhoneNumber", "064 123 4567");
        AssertCreated(root, "Role", UserRoles.Operator);
        Assert.True(root.GetProperty("IsActive").GetProperty("New").GetBoolean());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("IsActive").GetProperty("Old").ValueKind);
        Assert.True(root.GetProperty("MustChangePassword").GetProperty("New").GetBoolean());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("MustChangePassword").GetProperty("Old").ValueKind);
        Assert.True(root.GetProperty("TemporaryPasswordGenerated").GetBoolean());
        Assert.Equal(9, root.EnumerateObject().Count());
        Assert.DoesNotContain(created.PasswordHash!, entry.Changes, StringComparison.Ordinal);
        Assert.DoesNotContain(created.SecurityStamp!, entry.Changes, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_invalid_field_is_reported_at_once_under_its_camel_case_key_with_its_serbian_message()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);
        var request = new Dictionary<string, object?>
        {
            ["username"] = "ab",
            ["firstName"] = new string('a', 101),
            ["lastName"] = new string('b', 101),
            ["email"] = "a@",
            ["phoneNumber"] = new string('1', 33),
            ["role"] = "Superuser"
        };

        var response = await PostCreateAsync(client, request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        var errors = await ReadValidationErrorsAsync(response);
        Assert.Equal(
            new Dictionary<string, string[]>
            {
                ["email"] = [EmailMessage],
                ["firstName"] = [FirstNameMessage],
                ["lastName"] = [LastNameMessage],
                ["phoneNumber"] = [PhoneMessage],
                ["role"] = [RoleMessage],
                ["username"] = [UsernameMessage]
            },
            errors);
        await AssertNothingWrittenAsync(factory);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"username":"   ","firstName":" ","lastName":"\t","role":"  "}""")]
    [InlineData("""{"username":null,"firstName":null,"lastName":null,"role":null}""")]
    public async Task Missing_or_whitespace_only_required_fields_report_only_their_required_message(string json)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostCreateAsync(client, new StringContent(json, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = await ReadValidationErrorsAsync(response);
        Assert.Equal(
            new Dictionary<string, string[]>
            {
                ["firstName"] = [FirstNameMessage],
                ["lastName"] = [LastNameMessage],
                ["role"] = [RoleMessage],
                ["username"] = [UsernameMessage]
            },
            errors);
        await AssertNothingWrittenAsync(factory);
    }

    [Theory]
    [InlineData("username", "abc", true)]
    [InlineData("username", "ab", false)]
    [InlineData("username", "a-z.A_Z@0+9", true)]
    [InlineData("username", "šef", false)]
    [InlineData("username", "ime prezime", false)]
    [InlineData("firstName", "x", true)]
    [InlineData("phoneNumber", "1234567890 1234567890 12345678901", false)]
    [InlineData("phoneNumber", "1234567890   1234567890   1234567890", true)]
    [InlineData("role", "ADMINISTRATOR", true)]
    [InlineData("role", "1", false)]
    [InlineData("email", "ana@firma.rs", true)]
    [InlineData("email", "ana@firma", false)]
    [InlineData("email", "Ana <a@b.rs>", false)]
    public async Task Field_boundaries_are_checked_on_the_normalized_value(string field, string value, bool accepted)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);
        var request = ValidRequest(field == "username" ? value : NewUsername);
        request[field] = value;

        var response = await PostCreateAsync(client, request);

        if (accepted)
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }
        else
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal([field], (await ReadValidationErrorsAsync(response)).Keys);
        }
    }

    [Fact]
    public async Task Length_limits_hold_at_their_exact_boundaries()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);
        var atLimit = new Dictionary<string, object?>
        {
            ["username"] = new string('u', 50),
            ["firstName"] = new string('š', 100),
            ["lastName"] = " " + new string('ž', 100) + " ",
            ["email"] = new string('e', 256 - "@firma.rs".Length) + "@firma.rs",
            ["phoneNumber"] = new string('1', 32),
            ["role"] = UserRoles.Viewer
        };
        var overLimit = new Dictionary<string, object?>
        {
            ["username"] = new string('u', 51),
            ["firstName"] = new string('š', 101),
            ["lastName"] = new string('ž', 101),
            ["email"] = new string('e', 257 - "@firma.rs".Length) + "@firma.rs",
            ["phoneNumber"] = new string('1', 33),
            ["role"] = UserRoles.Viewer
        };

        var rejected = await PostCreateAsync(client, overLimit);
        var created = await PostCreateAsync(client, atLimit);

        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Equal(
            ["email", "firstName", "lastName", "phoneNumber", "username"],
            (await ReadValidationErrorsAsync(rejected)).Keys.Order(StringComparer.Ordinal));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
    }

    [Fact]
    public async Task Malformed_json_keeps_the_framework_response_and_writes_nothing()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);

        var response = await PostCreateAsync(
            client,
            new StringContent("""{"username":"novi""", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.True(body.RootElement.TryGetProperty("errors", out _));
        Assert.False(body.RootElement.TryGetProperty("code", out _));
        await AssertNothingWrittenAsync(factory);
    }

    [Theory]
    [InlineData(TakenUsername.SameCase)]
    [InlineData(TakenUsername.DifferentCase)]
    [InlineData(TakenUsername.DeactivatedAccount)]
    public async Task Taken_username_is_rejected_and_nothing_is_written(TakenUsername taken)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedUserAsync(factory, "postojeci", [UserRoles.Viewer], isActive: taken != TakenUsername.DeactivatedAccount);
        using var client = await SignInAdministratorAsync(factory);
        var usersBefore = await RecoveryTestData.CountAsync<ApplicationUser>(factory.Services);

        var response = await PostCreateAsync(
            client,
            ValidRequest(taken == TakenUsername.DifferentCase ? "POSTOJECI" : "postojeci"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "USERNAME_TAKEN", "Korisničko ime je već zauzeto.");
        Assert.Equal(usersBefore, await RecoveryTestData.CountAsync<ApplicationUser>(factory.Services));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Fact]
    public async Task Concurrent_creates_of_one_username_produce_one_201_and_one_username_taken()
    {
        await using var factory = await CreateFactoryAsync();
        using var firstClient = await SignInAdministratorAsync(factory);
        using var secondClient = await SignInAdministratorAsync(factory);
        var firstToken = await GetTokenAsync(firstClient);
        var secondToken = await GetTokenAsync(secondClient);

        // Both requests pass every check before the transaction before either transaction begins.
        factory.TransactionBarrier.Arm(participantCount: 2);
        var responses = await Task.WhenAll(
            PostCreateAsync(firstClient, ValidRequest(), firstToken),
            PostCreateAsync(secondClient, ValidRequest(), secondToken));

        Assert.True(factory.TransactionBarrier.Released);
        Assert.Equal(
            [HttpStatusCode.Created, HttpStatusCode.BadRequest],
            responses.Select(response => response.StatusCode).Order());
        await AssertApiErrorAsync(
            responses.Single(response => response.StatusCode == HttpStatusCode.BadRequest),
            "USERNAME_TAKEN",
            "Korisničko ime je već zauzeto.");
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.DoesNotContain(
            factory.LoggerProvider.Records,
            record => record.Level >= Microsoft.Extensions.Logging.LogLevel.Error
                && record.Category.EndsWith("ApiExceptionHandler", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(4, HttpStatusCode.Created)]
    [InlineData(5, HttpStatusCode.Created)]
    [InlineData(6, HttpStatusCode.BadRequest)]
    [InlineData(7, HttpStatusCode.BadRequest)]
    public async Task Create_is_rejected_while_six_or_more_accounts_are_active(int activeAccounts, HttpStatusCode expected)
    {
        await using var factory = await CreateFactoryAsync();
        // The administrator is the first active account; deactivated accounts do not count.
        for (var index = 1; index < activeAccounts; index++)
        {
            await SeedUserAsync(factory, $"aktivan{index}", [UserRoles.Operator]);
        }

        await SeedUserAsync(factory, "neaktivan", [UserRoles.Operator], isActive: false);
        using var client = await SignInAdministratorAsync(factory);
        var usersBefore = await RecoveryTestData.CountAsync<ApplicationUser>(factory.Services);

        var response = await PostCreateAsync(client, ValidRequest());

        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.BadRequest)
        {
            await AssertApiErrorAsync(
                response,
                "ACTIVE_ACCOUNT_LIMIT_REACHED",
                "Dostignut je najveći dozvoljeni broj aktivnih naloga.");
            Assert.Equal(usersBefore, await RecoveryTestData.CountAsync<ApplicationUser>(factory.Services));
            Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        }
    }

    [Fact]
    public async Task Taken_username_is_reported_before_the_active_account_limit()
    {
        await using var factory = await CreateFactoryAsync();
        for (var index = 1; index < ActiveAccountLimit.Maximum; index++)
        {
            await SeedUserAsync(factory, $"aktivan{index}", [UserRoles.Operator]);
        }

        using var client = await SignInAdministratorAsync(factory);

        var response = await PostCreateAsync(client, ValidRequest("aktivan1"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertApiErrorAsync(response, "USERNAME_TAKEN", "Korisničko ime je već zauzeto.");
    }

    [Fact]
    public async Task Deactivated_acting_administrator_gets_401_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);
        // Written directly: the security stamp stays the same, so only the in-transaction
        // re-check can notice the deactivation.
        await UpdateStoredUserAsync(factory, AdminUsername, user => user.IsActive = false);

        var response = await PostCreateAsync(client, ValidRequest());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        await AssertNothingWrittenAsync(factory);
    }

    [Fact]
    public async Task Acting_administrator_with_a_changed_security_stamp_gets_401_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);
        var token = await GetTokenAsync(client);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = await userManager.FindByNameAsync(AdminUsername);
            Assert.True((await userManager.UpdateSecurityStampAsync(admin!)).Succeeded);
        }

        var response = await PostCreateAsync(client, ValidRequest(), token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        await AssertNothingWrittenAsync(factory);
    }

    [Fact]
    public async Task Demoted_acting_administrator_gets_an_empty_403_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);
        var token = await GetTokenAsync(client);
        await ChangeRolesAsync(factory, AdminUsername, add: UserRoles.Operator, remove: UserRoles.Administrator);

        var response = await PostCreateAsync(client, ValidRequest(), token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        await AssertNothingWrittenAsync(factory);
    }

    [Fact]
    public async Task Missing_or_invalid_antiforgery_token_returns_400_and_writes_nothing()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);

        var missing = await PostCreateAsync(client, ValidRequest(), includeToken: false);
        var invalid = await PostCreateAsync(client, ValidRequest(), token: "neispravan-token");

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await AssertNothingWrittenAsync(factory);
    }

    [Fact]
    public async Task Exhausted_busy_retries_return_503_database_busy_and_commit_nothing()
    {
        await using var factory = await CreateFactoryAsync(busyTimeoutSeconds: 1);
        using var client = await SignInAdministratorAsync(factory);
        var token = await GetTokenAsync(client);

        HttpResponseMessage response;
        await using (var writeLock = await AcquireWriteLockAsync(factory.DatabasePath))
        {
            response = await PostCreateAsync(client, ValidRequest(), token);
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
            entry => entry.Contains("UserCreateTransaction exhausted its retry budget after 3 attempts", StringComparison.Ordinal));
        await AssertNothingWrittenAsync(factory);
    }

    internal static Dictionary<string, object?> ValidRequest(string username = NewUsername) => new()
    {
        ["username"] = username,
        ["firstName"] = "Marko",
        ["lastName"] = "Marković",
        ["email"] = "marko@firma.rs",
        ["phoneNumber"] = "064 123 4567",
        ["role"] = UserRoles.Operator
    };

    private static void AssertCreated(JsonElement root, string field, string expected)
    {
        var change = root.GetProperty(field);
        Assert.Equal(JsonValueKind.Null, change.GetProperty("Old").ValueKind);
        Assert.Equal(expected, change.GetProperty("New").GetString());
    }

    private static async Task AssertNothingWrittenAsync(AuthenticationWebApplicationFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Null(await userManager.FindByNameAsync(NewUsername));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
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

    private static async Task<string> CreateAndReadPasswordAsync(HttpClient client)
    {
        var response = await PostCreateAsync(client, ValidRequest());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        return body.RootElement.GetProperty("temporaryPassword").GetString()!;
    }

    private static Task<HttpResponseMessage> PostCreateAsync(
        HttpClient client,
        Dictionary<string, object?> body,
        string? token = null,
        bool includeToken = true) =>
        PostCreateAsync(client, JsonContent.Create(body), token, includeToken);

    private static async Task<HttpResponseMessage> PostCreateAsync(
        HttpClient client,
        HttpContent content,
        string? token = null,
        bool includeToken = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/users") { Content = content };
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
        string? email = null,
        string? phoneNumber = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = username,
            FirstName = "Ime",
            LastName = "Prezime-" + username,
            Email = email,
            PhoneNumber = phoneNumber,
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

    private static async Task ChangeRolesAsync(
        AuthenticationWebApplicationFactory factory,
        string username,
        string add,
        string remove)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByNameAsync(username);
        Assert.NotNull(user);
        Assert.True((await userManager.RemoveFromRoleAsync(user, remove)).Succeeded);
        Assert.True((await userManager.AddToRoleAsync(user, add)).Succeeded);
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
