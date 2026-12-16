using System.Globalization;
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

public sealed class DriverUpdateTests
{
    private const string Password = "Privremena1!";
    private const string Username = "korisnik";

    private const string FirstNameMessage = "Ime je obavezno i može imati najviše 100 karaktera.";
    private const string LastNameMessage = "Prezime je obavezno i može imati najviše 100 karaktera.";
    private const string PhoneMessage = "Broj telefona može imati najviše 32 karaktera.";
    private const string NoteMessage = "Napomena može imati najviše 1000 karaktera.";
    private const string VersionMessage = "Verzija vozača je obavezna.";
    private const string ConflictMessage = "Vozač je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.";

    private const string AuditFailureMessage = "Injected audit write failure after the driver update.";

    // Every stored field starts different from what ChangedRequest writes, so a missed or wrong
    // write is visible.
    private const string StoredFirstName = "Marko";
    private const string StoredLastName = "Petrović";
    private const string StoredPhone = "064 123 4567";
    private const string StoredNote = "Vozi kamion.";

    [Theory]
    [InlineData(UserRoles.Operator)]
    [InlineData(UserRoles.Administrator)]
    public async Task Operator_and_administrator_change_every_field_and_get_200_with_the_new_values_and_version(string role)
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedDriverAsync(factory, version: 4);
        using var client = await SignInNewUserAsync(factory, role);

        var response = await PutUpdateAsync(client, driver.Id, ChangedRequest(version: 4));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        using var body = await ReadJsonAsync(response);
        var updated = body.RootElement;
        Assert.Equal(
            ["id", "firstName", "lastName", "phoneNumber", "note", "currentVehicle", "isActive", "deactivation", "version"],
            updated.EnumerateObject().Select(property => property.Name));
        Assert.Equal(driver.Id, updated.GetProperty("id").GetInt32());
        Assert.Equal("Jovan", updated.GetProperty("firstName").GetString());
        Assert.Equal("Jović", updated.GetProperty("lastName").GetString());
        Assert.Equal("011 222 333", updated.GetProperty("phoneNumber").GetString());
        Assert.Equal("Samo kombi.", updated.GetProperty("note").GetString());
        Assert.True(updated.GetProperty("isActive").GetBoolean());
        Assert.Equal(5, updated.GetProperty("version").GetInt32());

        var stored = Assert.Single(await DriversAsync(factory));
        Assert.Equal("Jovan", stored.FirstName);
        Assert.Equal("Jović", stored.LastName);
        Assert.Equal("011 222 333", stored.PhoneNumber);
        Assert.Equal("Samo kombi.", stored.Note);
        Assert.Equal(5, stored.Version);
        Assert.True(stored.IsActive);

        var read = await client.GetAsync($"/api/drivers/{driver.Id}");
        Assert.Equal(updated.GetRawText(), (await ReadJsonAsync(read)).RootElement.GetRawText());
    }

    [Fact]
    public async Task Viewer_gets_an_empty_403_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedDriverAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        var response = await PutUpdateAsync(client, driver.Id, ChangedRequest(version: 1));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        AssertNoStore(response);
        await AssertNothingChangedAsync(factory);
    }

    [Fact]
    public async Task Restricted_session_gets_an_empty_403_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedDriverAsync(factory);
        await SeedUserAsync(factory, "privremeni", [UserRoles.Administrator], mustChangePassword: true);
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, "privremeni");

        var response = await PutUpdateAsync(client, driver.Id, ChangedRequest(version: 1));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        await AssertNothingChangedAsync(factory);
    }

    [Fact]
    public async Task Anonymous_request_gets_an_empty_401_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedDriverAsync(factory);
        using var client = factory.CreateHttpsClient();

        var response = await PutUpdateAsync(client, driver.Id, ChangedRequest(version: 1));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        await AssertNothingChangedAsync(factory);
    }

    [Fact]
    public async Task Missing_or_invalid_antiforgery_token_returns_400_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedDriverAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var missing = await PutUpdateAsync(client, driver.Id, ChangedRequest(version: 1), includeToken: false);
        var invalid = await PutUpdateAsync(client, driver.Id, ChangedRequest(version: 1), token: "invalid");

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await AssertNothingChangedAsync(factory);
    }

    [Fact]
    public async Task Unknown_identifier_returns_driver_not_found_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedDriverAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutUpdateAsync(client, 999, ChangedRequest(version: 1));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "DRIVER_NOT_FOUND", "Vozač nije pronađen.");
        await AssertNothingChangedAsync(factory);
    }

    // Both an older and a newer version than the stored one are stale: only equality is current.
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task Stale_version_returns_409_driver_version_conflict_and_nothing_changes(int sentVersion)
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedDriverAsync(factory, version: 3);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutUpdateAsync(client, driver.Id, ChangedRequest(sentVersion));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "DRIVER_VERSION_CONFLICT", ConflictMessage);
        await AssertNothingChangedAsync(factory, expectedVersion: 3);
    }

    // Two forms opened at version 1: the first save wins, and the second, which still sends 1,
    // is refused instead of overwriting the first.
    [Fact]
    public async Task Second_save_from_a_form_loaded_before_the_first_save_returns_409()
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedDriverAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var first = await PutUpdateAsync(client, driver.Id, ChangedRequest(version: 1));
        var secondRequest = ChangedRequest(version: 1);
        secondRequest["note"] = "Druga izmena.";
        var second = await PutUpdateAsync(client, driver.Id, secondRequest);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        await AssertApiErrorAsync(second, "DRIVER_VERSION_CONFLICT", ConflictMessage);
        var stored = Assert.Single(await DriversAsync(factory));
        Assert.Equal("Samo kombi.", stored.Note);
        Assert.Equal(2, stored.Version);
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Fact]
    public async Task Stale_unchanged_save_returns_409_not_a_no_op()
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedDriverAsync(factory, version: 2);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutUpdateAsync(client, driver.Id, UnchangedRequest(version: 1));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertApiErrorAsync(response, "DRIVER_VERSION_CONFLICT", ConflictMessage);
        await AssertNothingChangedAsync(factory, expectedVersion: 2);
    }

    [Fact]
    public async Task Unchanged_save_with_a_current_version_returns_200_without_a_write_or_an_audit_entry()
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedDriverAsync(factory, version: 3);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutUpdateAsync(client, driver.Id, UnchangedRequest(version: 3));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(3, body.RootElement.GetProperty("version").GetInt32());
        Assert.Equal(StoredLastName, body.RootElement.GetProperty("lastName").GetString());
        Assert.Equal(StoredNote, body.RootElement.GetProperty("note").GetString());
        await AssertNothingChangedAsync(factory, expectedVersion: 3);
    }

    // The comparison uses the normalized values, as they would be stored, never the raw request.
    [Fact]
    public async Task Save_that_differs_only_before_normalization_is_unchanged()
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedDriverAsync(factory, version: 3, phoneNumber: StoredPhone, note: null);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutUpdateAsync(client, driver.Id, new Dictionary<string, object?>
        {
            ["firstName"] = "  Marko ",
            ["lastName"] = "\tPetrović  ",
            ["phoneNumber"] = " 064   123  4567 ",
            ["note"] = "",
            ["version"] = 3
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(3, body.RootElement.GetProperty("version").GetInt32());
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("note").ValueKind);
        var stored = Assert.Single(await DriversAsync(factory));
        Assert.Equal(3, stored.Version);
        Assert.Equal(StoredFirstName, stored.FirstName);
        Assert.Equal(StoredLastName, stored.LastName);
        Assert.Equal(StoredPhone, stored.PhoneNumber);
        Assert.Null(stored.Note);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Fact]
    public async Task A_change_adds_exactly_one_audit_entry_with_only_the_changed_field()
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedDriverAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var actor = await FindUserAsync(factory, Username);
        var request = UnchangedRequest(version: 1);
        request["phoneNumber"] = "011 222 333";

        Assert.Equal(HttpStatusCode.OK, (await PutUpdateAsync(client, driver.Id, request)).StatusCode);

        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal(AuditActorTypes.SignedInUser, entry.ActorType);
        Assert.Equal(actor.Id, entry.ActorUserId);
        Assert.Equal(Username, entry.ActorName);
        Assert.Equal("DriverUpdated", entry.Operation);
        Assert.Equal("Driver", entry.EntityType);
        Assert.Equal(driver.Id.ToString(CultureInfo.InvariantCulture), entry.EntityId);
        Assert.Equal("Petrović Marko", entry.EntityKey);
        Assert.Equal(DateTime.UtcNow, entry.OccurredAtUtc, TimeSpan.FromMinutes(1));

        using var changes = JsonDocument.Parse(entry.Changes);
        Assert.Equal(["PhoneNumber"], changes.RootElement.EnumerateObject().Select(property => property.Name));
        AssertChange(changes.RootElement, "PhoneNumber", StoredPhone, "011 222 333");
        Assert.Equal(2, Assert.Single(await DriversAsync(factory)).Version);
    }

    [Fact]
    public async Task After_a_rename_the_entity_key_is_the_new_name_and_the_old_name_stays_in_the_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedDriverAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        var request = UnchangedRequest(version: 1);
        request["firstName"] = "Jovan";
        request["lastName"] = "Jović";

        Assert.Equal(HttpStatusCode.OK, (await PutUpdateAsync(client, driver.Id, request)).StatusCode);

        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal("Jović Jovan", entry.EntityKey);
        using var changes = JsonDocument.Parse(entry.Changes);
        Assert.Equal(["FirstName", "LastName"], changes.RootElement.EnumerateObject().Select(property => property.Name));
        AssertChange(changes.RootElement, "FirstName", StoredFirstName, "Jovan");
        AssertChange(changes.RootElement, "LastName", StoredLastName, "Jović");
    }

    [Fact]
    public async Task Clearing_the_phone_and_note_stores_null_and_records_null_as_the_new_value()
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedDriverAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var request = UnchangedRequest(version: 1);
        request["phoneNumber"] = "   ";
        request["note"] = null;

        Assert.Equal(HttpStatusCode.OK, (await PutUpdateAsync(client, driver.Id, request)).StatusCode);

        var stored = Assert.Single(await DriversAsync(factory));
        Assert.Null(stored.PhoneNumber);
        Assert.Null(stored.Note);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        using var changes = JsonDocument.Parse(entry.Changes);
        Assert.Equal(["PhoneNumber", "Note"], changes.RootElement.EnumerateObject().Select(property => property.Name));
        Assert.Equal(StoredPhone, changes.RootElement.GetProperty("PhoneNumber").GetProperty("Old").GetString());
        Assert.Equal(JsonValueKind.Null, changes.RootElement.GetProperty("PhoneNumber").GetProperty("New").ValueKind);
        Assert.Equal(StoredNote, changes.RootElement.GetProperty("Note").GetProperty("Old").GetString());
        Assert.Equal(JsonValueKind.Null, changes.RootElement.GetProperty("Note").GetProperty("New").ValueKind);
    }

    [Fact]
    public async Task Names_and_phone_are_whitespace_normalized_and_the_note_is_trimmed_with_its_line_breaks()
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedDriverAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutUpdateAsync(client, driver.Id, new Dictionary<string, object?>
        {
            ["firstName"] = "  Jovan   Ivan ",
            ["lastName"] = "\tJović  Antić  ",
            ["phoneNumber"] = "  011   222  333 ",
            ["note"] = "\n  Prvi red\nDrugi  red\r\n\nTreći red  \n",
            ["version"] = 1
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stored = Assert.Single(await DriversAsync(factory));
        Assert.Equal("Jovan Ivan", stored.FirstName);
        Assert.Equal("Jović Antić", stored.LastName);
        Assert.Equal("011 222 333", stored.PhoneNumber);
        Assert.Equal("Prvi red\nDrugi  red\r\n\nTreći red", stored.Note);
        Assert.Equal("Jović Antić Jovan Ivan", Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services)).EntityKey);
    }

    [Fact]
    public async Task Every_invalid_field_is_reported_at_once_under_its_camel_case_key_with_its_serbian_message()
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedDriverAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutUpdateAsync(client, driver.Id, new Dictionary<string, object?>
        {
            ["firstName"] = "   ",
            ["lastName"] = new string('P', 101),
            ["phoneNumber"] = new string('1', 33),
            ["note"] = new string('n', 1001)
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        var errors = await ReadValidationErrorsAsync(response);
        Assert.Equal(["firstName", "lastName", "note", "phoneNumber", "version"], errors.Keys);
        Assert.Equal([FirstNameMessage], errors["firstName"]);
        Assert.Equal([LastNameMessage], errors["lastName"]);
        Assert.Equal([PhoneMessage], errors["phoneNumber"]);
        Assert.Equal([NoteMessage], errors["note"]);
        Assert.Equal([VersionMessage], errors["version"]);
        await AssertNothingChangedAsync(factory);
    }

    // The request format is checked first: a missing version is a field error even when the
    // driver does not exist or the request would otherwise be stale.
    [Theory]
    [InlineData("""{"firstName":"Jovan","lastName":"Jović"}""", false)]
    [InlineData("""{"firstName":"Jovan","lastName":"Jović","version":null}""", false)]
    [InlineData("""{"firstName":"Jovan","lastName":"Jović"}""", true)]
    public async Task Missing_version_is_a_field_error_not_a_conflict(string json, bool unknownDriver)
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedDriverAsync(factory, version: 2);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutUpdateAsync(
            client,
            unknownDriver ? 999 : driver.Id,
            new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = await ReadValidationErrorsAsync(response);
        Assert.Equal(["version"], errors.Keys);
        Assert.Equal([VersionMessage], errors["version"]);
        await AssertNothingChangedAsync(factory, expectedVersion: 2);
    }

    public static TheoryData<string, string, bool> FieldBoundaries() => new()
    {
        { "firstName", new string('I', 100), true },
        { "firstName", new string('I', 101), false },
        { "lastName", new string('P', 100), true },
        { "lastName", new string('P', 101), false },
        { "lastName", "  " + new string('P', 100) + "  ", true },
        // 101 characters with one inner double space: 100 after whitespace normalization.
        { "firstName", new string('A', 50) + "  " + new string('B', 49), true },
        { "phoneNumber", new string('1', 32), true },
        { "phoneNumber", new string('1', 33), false },
        { "phoneNumber", new string('1', 16) + "  " + new string('1', 15), true },
        { "note", new string('n', 1000), true },
        { "note", new string('n', 1001), false },
        { "note", "\n " + new string('n', 1000) + " \n", true }
    };

    [Theory]
    [MemberData(nameof(FieldBoundaries))]
    public async Task Length_limits_hold_at_their_exact_boundaries(string field, string value, bool accepted)
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedDriverAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var request = UnchangedRequest(version: 1);
        request[field] = value;

        var response = await PutUpdateAsync(client, driver.Id, request);

        if (accepted)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(2, Assert.Single(await DriversAsync(factory)).Version);
        }
        else
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal([field], (await ReadValidationErrorsAsync(response)).Keys);
            await AssertNothingChangedAsync(factory);
        }
    }

    // The trigger fails the audit insert only once the driver row already holds the new version
    // in the same transaction, so the test proves that the earlier driver write is undone.
    [Fact]
    public async Task Failed_audit_write_after_the_driver_update_leaves_the_driver_unchanged()
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedDriverAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        await InstallAuditFailureAfterDriverUpdateAsync(factory.DatabasePath);

        var response = await PutUpdateAsync(client, driver.Id, ChangedRequest(version: 1));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        await AssertApiErrorAsync(response, "UNEXPECTED_ERROR", "Došlo je do neočekivane greške na serveru.");
        Assert.True(AuditFailureWasLogged(factory.LoggerProvider), "The injected audit failure did not fire.");
        await AssertNothingChangedAsync(factory);
    }

    [Fact]
    public async Task Exhausted_busy_retries_return_503_database_busy_and_commit_nothing()
    {
        await using var factory = await CreateFactoryAsync(busyTimeoutSeconds: 1);
        var driver = await SeedDriverAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var token = await GetTokenAsync(client);

        HttpResponseMessage response;
        await using (var writeLock = await AcquireWriteLockAsync(factory.DatabasePath))
        {
            response = await PutUpdateAsync(client, driver.Id, ChangedRequest(version: 1), token);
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
            entry => entry.Contains("DriverUpdateTransaction exhausted its retry budget after 3 attempts", StringComparison.Ordinal));
        await AssertNothingChangedAsync(factory);
    }

    private static Dictionary<string, object?> ChangedRequest(int version) => new()
    {
        ["firstName"] = "Jovan",
        ["lastName"] = "Jović",
        ["phoneNumber"] = "011 222 333",
        ["note"] = "Samo kombi.",
        ["version"] = version
    };

    private static Dictionary<string, object?> UnchangedRequest(int version) => new()
    {
        ["firstName"] = StoredFirstName,
        ["lastName"] = StoredLastName,
        ["phoneNumber"] = StoredPhone,
        ["note"] = StoredNote,
        ["version"] = version
    };

    private static void AssertChange(JsonElement root, string field, string expectedOld, string expectedNew)
    {
        var change = root.GetProperty(field);
        Assert.Equal(expectedOld, change.GetProperty("Old").GetString());
        Assert.Equal(expectedNew, change.GetProperty("New").GetString());
    }

    private static async Task InstallAuditFailureAfterDriverUpdateAsync(string databasePath)
    {
        await using var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        await connection.OpenAsync();
        await ExecuteAsync(
            connection,
            "CREATE TRIGGER FailAuditAfterDriverUpdate BEFORE INSERT ON AuditEntries "
            + "WHEN NEW.EntityType = 'Driver' AND EXISTS (SELECT 1 FROM Drivers "
            + "WHERE CAST(Id AS TEXT) = NEW.EntityId AND Version = 2 AND LastName = 'Jović') "
            + $"BEGIN SELECT RAISE(ABORT, '{AuditFailureMessage}'); END;");
    }

    private static bool AuditFailureWasLogged(ListLoggerProvider loggerProvider) =>
        loggerProvider.Records.Any(record =>
        {
            for (var exception = record.Exception; exception is not null; exception = exception.InnerException)
            {
                if (exception.Message.Contains(AuditFailureMessage, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        });

    /// <summary>The seeded driver still has every stored value and version, and nothing was audited.</summary>
    private static async Task AssertNothingChangedAsync(AuthenticationWebApplicationFactory factory, int expectedVersion = 1)
    {
        var stored = Assert.Single(await DriversAsync(factory));
        Assert.Equal(StoredFirstName, stored.FirstName);
        Assert.Equal(StoredLastName, stored.LastName);
        Assert.Equal(StoredPhone, stored.PhoneNumber);
        Assert.Equal(StoredNote, stored.Note);
        Assert.Equal(expectedVersion, stored.Version);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    private static async Task<List<Driver>> DriversAsync(AuthenticationWebApplicationFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Drivers.AsNoTracking().ToListAsync();
    }

    private static async Task<ApplicationUser> FindUserAsync(AuthenticationWebApplicationFactory factory, string username)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var user = await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByNameAsync(username);
        Assert.NotNull(user);
        return user;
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

    private static Task<HttpResponseMessage> PutUpdateAsync(
        HttpClient client,
        int id,
        Dictionary<string, object?> body,
        string? token = null,
        bool includeToken = true) =>
        PutUpdateAsync(client, id, JsonContent.Create(body), token, includeToken);

    private static async Task<HttpResponseMessage> PutUpdateAsync(
        HttpClient client,
        int id,
        HttpContent content,
        string? token = null,
        bool includeToken = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/drivers/{id}") { Content = content };
        if (includeToken)
        {
            request.Headers.Add("X-CSRF-TOKEN", token ?? await GetTokenAsync(client));
        }

        return await client.SendAsync(request);
    }

    private static async Task<string> GetTokenAsync(HttpClient client)
    {
        var token = await client.GetFromJsonAsync<AntiforgeryTokenDto>("/api/auth/antiforgery");
        Assert.NotNull(token);
        return token.RequestToken;
    }

    private static async Task<AuthenticationWebApplicationFactory> CreateFactoryAsync(int busyTimeoutSeconds = 5)
    {
        var factory = new AuthenticationWebApplicationFactory(busyTimeoutSeconds: busyTimeoutSeconds);
        await factory.InitializeDatabaseAsync();
        return factory;
    }

    private static async Task<Driver> SeedDriverAsync(
        AuthenticationWebApplicationFactory factory,
        int version = 1,
        string? phoneNumber = StoredPhone,
        string? note = StoredNote)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var driver = new Driver
        {
            FirstName = StoredFirstName,
            LastName = StoredLastName,
            PhoneNumber = phoneNumber,
            Note = note,
            Version = version
        };
        dbContext.Drivers.Add(driver);
        await dbContext.SaveChangesAsync();
        return driver;
    }

    private static async Task SeedUserAsync(
        AuthenticationWebApplicationFactory factory,
        string username,
        string[] roles,
        bool mustChangePassword = false)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                Assert.True((await roleManager.CreateAsync(new IdentityRole(role))).Succeeded);
            }
        }

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = username,
            FirstName = "Ime",
            LastName = "Prezime",
            MustChangePassword = mustChangePassword
        };
        Assert.True((await userManager.CreateAsync(user, Password)).Succeeded);
        foreach (var role in roles)
        {
            Assert.True((await userManager.AddToRoleAsync(user, role)).Succeeded);
        }
    }

    private static async Task<HttpClient> SignInNewUserAsync(AuthenticationWebApplicationFactory factory, string role)
    {
        await SeedUserAsync(factory, Username, [role]);
        var client = factory.CreateHttpsClient();
        await SignInAsync(client, Username);
        return client;
    }

    private static async Task SignInAsync(HttpClient client, string username)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-in")
        {
            Content = JsonContent.Create(new SignInRequestDto { Username = username, Password = Password })
        };
        request.Headers.Add("X-CSRF-TOKEN", await GetTokenAsync(client));
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request)).StatusCode);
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
