using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using TransportManager.Api.Domain;
using TransportManager.Api.Tests.Infrastructure;
using static TransportManager.Api.Tests.Controllers.ClientTestSupport;

namespace TransportManager.Api.Tests.Controllers;

public sealed class ClientUpdateTests
{
    private const string NameMessage = "Naziv je obavezan i može imati najviše 200 karaktera.";
    private const string CityMessage = "Grad je obavezan i može imati najviše 100 karaktera.";
    private const string TaxNumberMessage =
        "PIB je obavezan, mora imati od 2 do 30 karaktera, može sadržati samo latinična slova A–Z, cifre, razmake i znakove - . / i mora imati bar jednu cifru.";
    private const string VersionMessage = "Verzija klijenta je obavezna.";
    private const string ConflictMessage = "Klijent je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.";

    private const string NameTaken = "CLIENT_NAME_TAKEN";
    private const string TaxNumberTaken = "CLIENT_TAX_NUMBER_TAKEN";
    private const string AuditFailureMessage = "Injected audit write failure after the client update.";

    // Every stored field differs from what the changing requests write, so a wrong write is visible.
    private const string StoredName = "Šabac Trans";
    private const string StoredTaxNumber = "100-123.456";
    private const string StoredCity = "Šabac";

    [Theory]
    [InlineData(UserRoles.Operator)]
    [InlineData(UserRoles.Administrator)]
    public async Task Operator_and_administrator_change_every_field_and_get_200_with_the_new_values_and_version(string role)
    {
        await using var factory = await CreateFactoryAsync();
        var edited = await SeedAsync(factory, version: 4);
        using var client = await SignInNewUserAsync(factory, role);

        var response = await PutUpdateAsync(client, edited.Id, "  Čačak   Prevoz ", " ATU12345678 ", " Gornji   Milanovac ", 4);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(
            ["id", "name", "taxNumber", "city", "isActive", "version"],
            body.RootElement.EnumerateObject().Select(property => property.Name));
        Assert.Equal(edited.Id, body.RootElement.GetProperty("id").GetInt32());
        Assert.Equal("Čačak Prevoz", body.RootElement.GetProperty("name").GetString());
        Assert.Equal("ATU12345678", body.RootElement.GetProperty("taxNumber").GetString());
        Assert.Equal("Gornji Milanovac", body.RootElement.GetProperty("city").GetString());
        Assert.True(body.RootElement.GetProperty("isActive").GetBoolean());
        Assert.Equal(5, body.RootElement.GetProperty("version").GetInt32());

        var stored = Assert.Single(await ClientsAsync(factory));
        Assert.Equal("Čačak Prevoz", stored.Name);
        Assert.Equal("ČAČAK PREVOZ", stored.NameKey);
        Assert.Equal("ATU12345678", stored.TaxNumber);
        Assert.Equal("ATU12345678", stored.TaxNumberKey);
        Assert.Equal("Gornji Milanovac", stored.City);
        Assert.True(stored.IsActive);
        Assert.Equal(5, stored.Version);
    }

    [Fact]
    public async Task Viewer_restricted_and_anonymous_callers_are_refused_with_an_empty_reply_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var edited = await SeedAsync(factory);
        using var viewer = await SignInNewUserAsync(factory, UserRoles.Viewer, "posmatrac");
        using var restricted = await SignInNewUserAsync(factory, UserRoles.Operator, "privremeni", mustChangePassword: true);
        using var anonymous = factory.CreateHttpsClient();

        await AssertEmptyAsync(await PutUpdateAsync(viewer, edited.Id, "Metalac", "1 1", "Bor", 1), HttpStatusCode.Forbidden);
        await AssertEmptyAsync(await PutUpdateAsync(restricted, edited.Id, "Metalac", "1 1", "Bor", 1), HttpStatusCode.Forbidden);
        await AssertEmptyAsync(await PutUpdateAsync(anonymous, edited.Id, "Metalac", "1 1", "Bor", 1), HttpStatusCode.Unauthorized);
        await AssertNothingChangedAsync(factory);
    }

    [Fact]
    public async Task Missing_or_invalid_anti_forgery_token_is_refused_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var edited = await SeedAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var missing = await PutUpdateAsync(client, edited.Id, Body("Metalac", "11", "Bor", 1), includeToken: false);
        var invalid = await PutUpdateAsync(client, edited.Id, Body("Metalac", "11", "Bor", 1), token: "invalid");

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await AssertNothingChangedAsync(factory);
    }

    [Fact]
    public async Task Every_invalid_field_is_reported_at_once_before_any_other_check()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        // The client does not exist and the version is missing: the format still comes first.
        var errors = await ReadValidationErrorsAsync(await PutUpdateAsync(
            client,
            999,
            new StringContent("""{"name":" ","taxNumber":"abc","city":null}""", Encoding.UTF8, "application/json")));

        Assert.Equal(["city", "name", "taxNumber", "version"], errors.Keys);
        Assert.Equal([CityMessage], errors["city"]);
        Assert.Equal([NameMessage], errors["name"]);
        Assert.Equal([TaxNumberMessage], errors["taxNumber"]);
        Assert.Equal([VersionMessage], errors["version"]);
        await AssertNothingChangedAsync(factory);
    }

    public static TheoryData<string, string, bool> FieldBoundaries() => new()
    {
        { "name", new string('N', 200), true },
        { "name", new string('N', 201), false },
        { "taxNumber", "1A", true },
        { "taxNumber", "1", false },
        { "taxNumber", new string('1', 30), true },
        { "taxNumber", new string('1', 31), false },
        { "city", new string('G', 100), true },
        { "city", new string('G', 101), false }
    };

    [Theory]
    [MemberData(nameof(FieldBoundaries))]
    public async Task Field_limits_hold_at_their_exact_boundaries(string field, string value, bool accepted)
    {
        await using var factory = await CreateFactoryAsync();
        var edited = await SeedAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutUpdateAsync(
            client,
            edited.Id,
            field == "name" ? value : StoredName,
            field == "taxNumber" ? value : StoredTaxNumber,
            field == "city" ? value : StoredCity,
            1);

        if (accepted)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(2, Assert.Single(await ClientsAsync(factory)).Version);
        }
        else
        {
            Assert.Equal([field], (await ReadValidationErrorsAsync(response)).Keys);
            await AssertNothingChangedAsync(factory);
        }
    }

    [Fact]
    public async Task Unknown_identifier_is_client_not_found_also_when_the_name_is_taken()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        await AssertApiErrorAsync(
            await PutUpdateAsync(client, 999, StoredName, StoredTaxNumber, StoredCity, 7),
            HttpStatusCode.NotFound,
            "CLIENT_NOT_FOUND",
            "Klijent nije pronađen.");
        await AssertNothingChangedAsync(factory);
    }

    // Both an older and a newer version than the stored one are stale: only equality is current.
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task Stale_version_returns_409_and_nothing_changes(int sentVersion)
    {
        await using var factory = await CreateFactoryAsync();
        var edited = await SeedAsync(factory, version: 3);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        await AssertVersionConflictAsync(await PutUpdateAsync(client, edited.Id, "Metalac", "11", "Bor", sentVersion));
        await AssertNothingChangedAsync(factory, expectedVersion: 3);
    }

    [Fact]
    public async Task Stale_version_is_reported_before_a_taken_name_and_tax_number_and_before_an_unchanged_save()
    {
        await using var factory = await CreateFactoryAsync();
        var edited = await SeedAsync(factory, version: 3);
        await SeedClientAsync(factory, "Metalac", "200");
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        await AssertVersionConflictAsync(await PutUpdateAsync(client, edited.Id, "Metalac", "200", StoredCity, 2));
        await AssertVersionConflictAsync(await PutUpdateAsync(client, edited.Id, StoredName, StoredTaxNumber, StoredCity, 2));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    // The request differs from the stored values only before normalization, so nothing changes.
    [Theory]
    [InlineData(StoredName, StoredTaxNumber, StoredCity)]
    [InlineData("  Šabac   Trans ", " 100-123.456 ", "\tŠabac ")]
    [InlineData("S\u030Cabac Trans", StoredTaxNumber, "S\u030Cabac")]
    public async Task Unchanged_save_returns_200_without_a_new_version_or_an_audit_entry(string name, string taxNumber, string city)
    {
        await using var factory = await CreateFactoryAsync();
        var edited = await SeedAsync(factory, version: 3);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutUpdateAsync(client, edited.Id, name, taxNumber, city, 3);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(3, body.RootElement.GetProperty("version").GetInt32());
        Assert.Equal(StoredName, body.RootElement.GetProperty("name").GetString());
        await AssertNothingChangedAsync(factory, expectedVersion: 3);
    }

    [Theory]
    [InlineData("City", StoredName, StoredTaxNumber, "Bor", StoredCity, "Bor")]
    [InlineData("TaxNumber", StoredName, "200", StoredCity, StoredTaxNumber, "200")]
    // After a rename the entity key is the new name, and the old name stays in the changes.
    [InlineData("Name", "Čačak Prevoz", StoredTaxNumber, StoredCity, StoredName, "Čačak Prevoz")]
    public async Task A_change_adds_one_audit_entry_with_only_the_changed_field_and_the_current_name_as_its_key(
        string changedField,
        string name,
        string taxNumber,
        string city,
        string expectedOld,
        string expectedNew)
    {
        await using var factory = await CreateFactoryAsync();
        var edited = await SeedAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        Assert.Equal(HttpStatusCode.OK, (await PutUpdateAsync(client, edited.Id, name, taxNumber, city, 1)).StatusCode);

        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal("ClientUpdated", entry.Operation);
        Assert.Equal("Client", entry.EntityType);
        Assert.Equal(edited.Id.ToString(CultureInfo.InvariantCulture), entry.EntityId);
        Assert.Equal(name, entry.EntityKey);
        Assert.Equal("SignedInUser", entry.ActorType);
        Assert.Equal("korisnik", entry.ActorName);
        Assert.False(string.IsNullOrEmpty(entry.ActorUserId));
        using var changes = JsonDocument.Parse(entry.Changes);
        var change = Assert.Single(changes.RootElement.EnumerateObject());
        Assert.Equal(changedField, change.Name);
        Assert.Equal(expectedOld, change.Value.GetProperty("Old").GetString());
        Assert.Equal(expectedNew, change.Value.GetProperty("New").GetString());
    }

    // The same comparison value, so the client must not conflict with itself, but another stored text.
    [Theory]
    [InlineData("šabac trans", StoredTaxNumber)]
    [InlineData("ŠABAC TRANS", StoredTaxNumber)]
    [InlineData(StoredName, "100123456")]
    public async Task Own_name_or_tax_number_in_another_spelling_is_saved_as_a_change(string name, string taxNumber)
    {
        await using var factory = await CreateFactoryAsync();
        var edited = await SeedAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        Assert.Equal(HttpStatusCode.OK, (await PutUpdateAsync(client, edited.Id, name, taxNumber, StoredCity, 1)).StatusCode);

        var stored = Assert.Single(await ClientsAsync(factory));
        Assert.Equal(name, stored.Name);
        Assert.Equal(taxNumber, stored.TaxNumber);
        Assert.Equal(2, stored.Version);
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    // An inactive client still holds its values, and the message then says that it is inactive.
    [Theory]
    [InlineData("čačak  prevoz", "300", true, NameTaken)]
    [InlineData("C\u030Cac\u030Cak Prevoz", "300", true, NameTaken)]
    [InlineData("Čačak Prevoz", "300", false, NameTaken)]
    [InlineData("Novi", "atu/123", true, TaxNumberTaken)]
    [InlineData("Novi", "ATU 123", false, TaxNumberTaken)]
    // With both taken, only the tax number is reported.
    [InlineData("Čačak Prevoz", "ATU123", true, TaxNumberTaken)]
    public async Task Name_or_tax_number_of_another_client_is_refused_and_nothing_changes(
        string name,
        string taxNumber,
        bool otherIsActive,
        string expectedCode)
    {
        await using var factory = await CreateFactoryAsync();
        var edited = await SeedAsync(factory);
        await SeedClientAsync(factory, "Čačak Prevoz", "ATU-123", isActive: otherIsActive);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        await AssertApiErrorAsync(
            await PutUpdateAsync(client, edited.Id, name, taxNumber, "Bor", 1),
            HttpStatusCode.BadRequest,
            expectedCode,
            (expectedCode == NameTaken
                ? "Klijent Čačak Prevoz već postoji."
                : "Klijent sa PIB-om ATU-123 već postoji: Čačak Prevoz.")
            + (otherIsActive ? "" : " Neaktivan je. Obratite se administratoru da ga ponovo aktivira."));

        AssertStored((await ClientsAsync(factory)).Single(stored => stored.Id == edited.Id), expectedVersion: 1);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Fact]
    public async Task After_a_change_the_old_name_and_tax_number_are_free_and_the_new_ones_are_refused()
    {
        await using var factory = await CreateFactoryAsync();
        var edited = await SeedAsync(factory);
        var other = await SeedClientAsync(factory, "Drugi", "300");
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        Assert.Equal(
            HttpStatusCode.OK,
            (await PutUpdateAsync(client, edited.Id, "Čačak Prevoz", "ATU-123", StoredCity, 1)).StatusCode);

        await AssertApiErrorAsync(
            await PutUpdateAsync(client, other.Id, "čačak prevoz", "300", "Bor", 1),
            HttpStatusCode.BadRequest, NameTaken, "Klijent Čačak Prevoz već postoji.");
        await AssertApiErrorAsync(
            await PostCreateAsync(client, "Novi", "atu123"),
            HttpStatusCode.BadRequest, TaxNumberTaken, "Klijent sa PIB-om ATU-123 već postoji: Čačak Prevoz.");

        // One free value goes to an edited client, the other to a new one.
        Assert.Equal(HttpStatusCode.OK, (await PutUpdateAsync(client, other.Id, "šabac trans", "300", "Bor", 1)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await PostCreateAsync(client, "Novi", "100123456")).StatusCode);
    }

    // Both requests reach the barrier before either transaction begins; the write lock then
    // serializes them, and the second reads what the first one saved.
    [Theory]
    [InlineData("Čačak Prevoz", "111", "čačak  prevoz", "222", NameTaken)]
    [InlineData("Novi prvi", "300-1", "Novi drugi", "300/1", TaxNumberTaken)]
    [InlineData("Čačak Prevoz", "300-1", "čačak prevoz", "3001", TaxNumberTaken)]
    public async Task Of_two_simultaneous_edits_to_one_name_or_tax_number_one_succeeds_and_the_other_is_refused(
        string firstName,
        string firstTaxNumber,
        string secondName,
        string secondTaxNumber,
        string expectedCode)
    {
        await using var factory = await CreateFactoryAsync();
        var first = await SeedClientAsync(factory, "Prvi", "111");
        var second = await SeedClientAsync(factory, "Drugi", "222");
        using var firstClient = await SignInNewUserAsync(factory, UserRoles.Operator);
        using var secondClient = await SignInNewUserAsync(factory, UserRoles.Administrator, "drugi");
        var firstToken = await GetTokenAsync(firstClient);
        var secondToken = await GetTokenAsync(secondClient);

        factory.TransactionBarrier.Arm(participantCount: 2);
        var responses = await Task.WhenAll(
            PutUpdateAsync(firstClient, first.Id, Body(firstName, firstTaxNumber, "Bor", 1), firstToken),
            PutUpdateAsync(secondClient, second.Id, Body(secondName, secondTaxNumber, "Bor", 1), secondToken));

        Assert.True(factory.TransactionBarrier.Released);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        var clients = await ClientsAsync(factory);
        var winner = Assert.Single(clients, stored => stored.Version == 2);
        var loser = Assert.Single(clients, stored => stored.Version == 1);
        await AssertApiErrorAsync(
            responses.Single(response => response.StatusCode != HttpStatusCode.OK),
            HttpStatusCode.BadRequest,
            expectedCode,
            expectedCode == NameTaken
                ? $"Klijent {winner.Name} već postoji."
                : $"Klijent sa PIB-om {winner.TaxNumber} već postoji: {winner.Name}.");
        Assert.Equal(loser.Id == first.Id ? "Prvi" : "Drugi", loser.Name);
        Assert.Equal(loser.Id == first.Id ? "111" : "222", loser.TaxNumber);
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        AssertNoUnexpectedError(factory);
    }

    [Fact]
    public async Task Of_two_simultaneous_edits_of_one_client_one_succeeds_and_the_other_gets_409()
    {
        await using var factory = await CreateFactoryAsync();
        var edited = await SeedAsync(factory);
        using var firstClient = await SignInNewUserAsync(factory, UserRoles.Operator);
        using var secondClient = await SignInNewUserAsync(factory, UserRoles.Administrator, "drugi");
        var firstToken = await GetTokenAsync(firstClient);
        var secondToken = await GetTokenAsync(secondClient);

        factory.TransactionBarrier.Arm(participantCount: 2);
        var responses = await Task.WhenAll(
            PutUpdateAsync(firstClient, edited.Id, Body(StoredName, StoredTaxNumber, "Bor", 1), firstToken),
            PutUpdateAsync(secondClient, edited.Id, Body(StoredName, StoredTaxNumber, "Niš", 1), secondToken));

        Assert.True(factory.TransactionBarrier.Released);
        var winnerIndex = responses[0].StatusCode == HttpStatusCode.OK ? 0 : 1;
        Assert.Equal(HttpStatusCode.OK, responses[winnerIndex].StatusCode);
        await AssertVersionConflictAsync(responses[1 - winnerIndex]);
        var stored = Assert.Single(await ClientsAsync(factory));
        Assert.Equal(winnerIndex == 0 ? "Bor" : "Niš", stored.City);
        Assert.Equal(2, stored.Version);
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        AssertNoUnexpectedError(factory);
    }

    // The trigger fails the audit insert only once the client row already holds the new version in
    // the same transaction, so the test proves that the earlier client write is undone.
    [Fact]
    public async Task Failed_audit_write_after_the_client_update_leaves_the_client_unchanged()
    {
        await using var factory = await CreateFactoryAsync();
        var edited = await SeedAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        await using (await ExecuteOnOwnConnectionAsync(
            factory.DatabasePath,
            "CREATE TRIGGER FailAuditAfterClientUpdate BEFORE INSERT ON AuditEntries "
            + "WHEN NEW.EntityType = 'Client' AND EXISTS (SELECT 1 FROM Clients "
            + "WHERE CAST(Id AS TEXT) = NEW.EntityId AND Version = 2 AND Name = 'Metalac') "
            + $"BEGIN SELECT RAISE(ABORT, '{AuditFailureMessage}'); END;"))
        {
        }

        var response = await PutUpdateAsync(client, edited.Id, "Metalac", "11", "Bor", 1);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains(
            factory.LoggerProvider.Records,
            record => record.Exception?.ToString().Contains(AuditFailureMessage, StringComparison.Ordinal) == true);
        await AssertNothingChangedAsync(factory);
    }

    [Fact]
    public async Task Database_that_stays_locked_returns_database_busy_and_a_later_save_succeeds()
    {
        await using var factory = await CreateFactoryAsync(busyTimeoutSeconds: 1);
        var edited = await SeedAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var token = await GetTokenAsync(client);

        await using (await ExecuteOnOwnConnectionAsync(factory.DatabasePath, "BEGIN IMMEDIATE;"))
        {
            await AssertApiErrorAsync(
                await PutUpdateAsync(client, edited.Id, Body("Metalac", "11", "Bor", 1), token),
                HttpStatusCode.ServiceUnavailable,
                "DATABASE_BUSY",
                "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.");
        }

        await AssertNothingChangedAsync(factory);
        Assert.Equal(
            HttpStatusCode.OK,
            (await PutUpdateAsync(client, edited.Id, Body("Metalac", "11", "Bor", 1), token)).StatusCode);
    }

    private static Task<Client> SeedAsync(AuthenticationWebApplicationFactory factory, int version = 1) =>
        SeedClientAsync(factory, StoredName, StoredTaxNumber, StoredCity, version: version);

    private static JsonContent Body(string name, string taxNumber, string city, int version) =>
        JsonContent.Create(new { name, taxNumber, city, version });

    private static Task<HttpResponseMessage> PutUpdateAsync(
        HttpClient client, int id, string name, string taxNumber, string city, int version) =>
        PutUpdateAsync(client, id, Body(name, taxNumber, city, version));

    private static async Task<HttpResponseMessage> PutUpdateAsync(
        HttpClient client,
        int id,
        HttpContent content,
        string? token = null,
        bool includeToken = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/clients/{id}") { Content = content };
        if (includeToken)
        {
            request.Headers.Add("X-CSRF-TOKEN", token ?? await GetTokenAsync(client));
        }

        return await client.SendAsync(request);
    }

    private static Task AssertVersionConflictAsync(HttpResponseMessage response) =>
        AssertApiErrorAsync(response, HttpStatusCode.Conflict, "CLIENT_VERSION_CONFLICT", ConflictMessage);

    private static void AssertStored(Client stored, int expectedVersion)
    {
        Assert.Equal(StoredName, stored.Name);
        Assert.Equal("ŠABAC TRANS", stored.NameKey);
        Assert.Equal(StoredTaxNumber, stored.TaxNumber);
        Assert.Equal("100123456", stored.TaxNumberKey);
        Assert.Equal(StoredCity, stored.City);
        Assert.True(stored.IsActive);
        Assert.Equal(expectedVersion, stored.Version);
    }

    /// <summary>The only client still has every stored value and version, and nothing was audited.</summary>
    private static async Task AssertNothingChangedAsync(AuthenticationWebApplicationFactory factory, int expectedVersion = 1)
    {
        AssertStored(Assert.Single(await ClientsAsync(factory)), expectedVersion);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    private static void AssertNoUnexpectedError(AuthenticationWebApplicationFactory factory) =>
        Assert.DoesNotContain(
            factory.LoggerProvider.Records,
            record => record.Level >= LogLevel.Error
                && record.Category.EndsWith("ApiExceptionHandler", StringComparison.Ordinal));
}
