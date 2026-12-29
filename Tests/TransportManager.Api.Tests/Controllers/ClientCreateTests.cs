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

// The OperatorOrAdministrator policy itself is covered in DriverCreateTests; here it guards the
// client endpoint.
public sealed class ClientCreateTests
{
    private const string NameMessage = "Naziv je obavezan i može imati najviše 200 karaktera.";
    private const string CityMessage = "Grad je obavezan i može imati najviše 100 karaktera.";
    private const string TaxNumberMessage =
        "PIB je obavezan, mora imati od 2 do 30 karaktera, može sadržati samo latinična slova A–Z, cifre, razmake i znakove - . / i mora imati bar jednu cifru.";

    private const string NameTaken = "CLIENT_NAME_TAKEN";
    private const string TaxNumberTaken = "CLIENT_TAX_NUMBER_TAKEN";
    private const string AuditFailureMessage = "Injected audit write failure after the client insert.";

    [Theory]
    [InlineData(UserRoles.Operator)]
    [InlineData(UserRoles.Administrator)]
    public async Task Operator_and_administrator_get_201_with_the_normalized_client_and_a_location_that_resolves(string role)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, role);

        var response = await PostCreateAsync(client, "  Šabac   Trans ", " atu 123-45.678 ", " Novi   Sad ");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        AssertNoStore(response);
        using var body = await ReadJsonAsync(response);
        var created = body.RootElement;
        Assert.Equal(
            ["id", "name", "taxNumber", "city", "isActive", "version"],
            created.EnumerateObject().Select(property => property.Name));
        Assert.Equal("Šabac Trans", created.GetProperty("name").GetString());
        Assert.Equal("atu 123-45.678", created.GetProperty("taxNumber").GetString());
        Assert.Equal("Novi Sad", created.GetProperty("city").GetString());
        Assert.True(created.GetProperty("isActive").GetBoolean());
        Assert.Equal(1, created.GetProperty("version").GetInt32());

        var id = created.GetProperty("id").GetInt32();
        Assert.NotNull(response.Headers.Location);
        Assert.EndsWith($"/api/clients/{id}", response.Headers.Location.ToString(), StringComparison.Ordinal);
        using var read = await ReadJsonAsync(await client.GetAsync(response.Headers.Location));
        Assert.Equal(created.GetRawText(), read.RootElement.GetRawText());

        var stored = Assert.Single(await ClientsAsync(factory));
        Assert.Equal("ŠABAC TRANS", stored.NameKey);
        Assert.Equal("ATU12345678", stored.TaxNumberKey);
    }

    [Fact]
    public async Task Create_writes_one_audit_entry_with_every_field_and_the_name_as_its_key()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        using var created = await ReadJsonAsync(await PostCreateAsync(client, "Šabac Trans", "100-123.456", "Šabac"));

        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal("ClientCreated", entry.Operation);
        Assert.Equal("Client", entry.EntityType);
        Assert.Equal(
            created.RootElement.GetProperty("id").GetInt32().ToString(CultureInfo.InvariantCulture),
            entry.EntityId);
        Assert.Equal("Šabac Trans", entry.EntityKey);
        Assert.Equal("SignedInUser", entry.ActorType);
        Assert.Equal("korisnik", entry.ActorName);
        Assert.False(string.IsNullOrEmpty(entry.ActorUserId));
        using var changes = JsonDocument.Parse(entry.Changes);
        Assert.Equal(
            ["Name", "TaxNumber", "City", "IsActive"],
            changes.RootElement.EnumerateObject().Select(property => property.Name));
        Assert.All(
            changes.RootElement.EnumerateObject(),
            change => Assert.Equal(JsonValueKind.Null, change.Value.GetProperty("Old").ValueKind));
        Assert.Equal("Šabac Trans", changes.RootElement.GetProperty("Name").GetProperty("New").GetString());
        Assert.Equal("100-123.456", changes.RootElement.GetProperty("TaxNumber").GetProperty("New").GetString());
        Assert.Equal("Šabac", changes.RootElement.GetProperty("City").GetProperty("New").GetString());
        Assert.True(changes.RootElement.GetProperty("IsActive").GetProperty("New").GetBoolean());
    }

    [Fact]
    public async Task Separate_accents_in_the_name_and_city_are_saved_returned_and_audited_as_one_character()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PostCreateAsync(client, "S\u030Cabac Trans", "111", "C\u030Cac\u030Cak");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var created = await ReadJsonAsync(response);
        Assert.Equal("\u0160abac Trans", created.RootElement.GetProperty("name").GetString());
        Assert.Equal("\u010Ca\u010Dak", created.RootElement.GetProperty("city").GetString());
        var stored = Assert.Single(await ClientsAsync(factory));
        Assert.Equal("\u0160abac Trans", stored.Name);
        Assert.Equal("\u010Ca\u010Dak", stored.City);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal("\u0160abac Trans", entry.EntityKey);
        using var changes = JsonDocument.Parse(entry.Changes);
        Assert.Equal("\u0160abac Trans", changes.RootElement.GetProperty("Name").GetProperty("New").GetString());
        Assert.Equal("\u010Ca\u010Dak", changes.RootElement.GetProperty("City").GetProperty("New").GetString());
    }

    [Fact]
    public async Task Text_that_cannot_be_converted_to_one_character_letters_is_saved_as_typed()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PostCreateAsync(client, "Metalac\uFFFE", "111", "Bor\uFFFE");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var stored = Assert.Single(await ClientsAsync(factory));
        Assert.Equal("Metalac\uFFFE", stored.Name);
        Assert.Equal("Bor\uFFFE", stored.City);
    }

    [Fact]
    public async Task Viewer_restricted_and_anonymous_callers_are_refused_with_an_empty_reply_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        using var viewer = await SignInNewUserAsync(factory, UserRoles.Viewer, "posmatrac");
        using var restricted = await SignInNewUserAsync(factory, UserRoles.Operator, "privremeni", mustChangePassword: true);
        using var anonymous = factory.CreateHttpsClient();

        await AssertEmptyAsync(await PostCreateAsync(viewer, "Metalac", "1 1"), HttpStatusCode.Forbidden);
        await AssertEmptyAsync(await PostCreateAsync(restricted, "Metalac", "1 1"), HttpStatusCode.Forbidden);
        await AssertEmptyAsync(await PostCreateAsync(anonymous, "Metalac", "1 1"), HttpStatusCode.Unauthorized);
        await AssertNothingWrittenAsync(factory);
    }

    [Fact]
    public async Task Missing_anti_forgery_header_is_refused_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PostCreateAsync(
            client,
            JsonContent.Create(new { name = "Metalac", taxNumber = "100123456", city = "Beograd" }),
            includeToken: false);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertNothingWrittenAsync(factory);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"name":null,"taxNumber":"","city":"   "}""")]
    public async Task Missing_or_blank_fields_each_report_their_message_once(string json)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var errors = await ReadValidationErrorsAsync(
            await PostCreateAsync(client, new StringContent(json, Encoding.UTF8, "application/json")));

        Assert.Equal(["city", "name", "taxNumber"], errors.Keys);
        Assert.Equal([CityMessage], errors["city"]);
        Assert.Equal([NameMessage], errors["name"]);
        Assert.Equal([TaxNumberMessage], errors["taxNumber"]);
        await AssertNothingWrittenAsync(factory);
    }

    [Theory]
    [InlineData("1")] // one character
    [InlineData(" 1 ")] // one character after trimming
    [InlineData("1234567890123456789012345678901")] // 31 characters
    [InlineData("ATU")] // no digit
    [InlineData("-./")] // no digit
    [InlineData("АТУ12345678")] // Cyrillic letters that look like ATU
    [InlineData("Š12345678")]
    [InlineData("١٢٣")] // digits, but not 0-9
    [InlineData("100_123")]
    [InlineData("100,123")]
    [InlineData("100\t123")]
    public async Task Tax_number_outside_the_rules_is_a_field_error_and_nothing_is_saved(string taxNumber)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var errors = await ReadValidationErrorsAsync(await PostCreateAsync(client, "Metalac", taxNumber));

        var error = Assert.Single(errors);
        Assert.Equal("taxNumber", error.Key);
        Assert.Equal([TaxNumberMessage], error.Value);
        await AssertNothingWrittenAsync(factory);
    }

    [Theory]
    [InlineData("12")] // exactly 2
    [InlineData("  123456789012345678901234567890  ")] // exactly 30 after trimming
    [InlineData("ATU12345678")]
    [InlineData("atu12345678")]
    [InlineData("A-1")] // one digit
    [InlineData("100 12-3.4/56")]
    public async Task Tax_number_within_the_rules_is_stored_as_typed(string taxNumber)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PostCreateAsync(client, "Metalac", taxNumber);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(taxNumber.Trim(), Assert.Single(await ClientsAsync(factory)).TaxNumber);
    }

    [Fact]
    public async Task Name_and_city_are_limited_after_whitespace_normalization()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var tooLong = await ReadValidationErrorsAsync(
            await PostCreateAsync(client, new string('N', 201), "100123456", new string('G', 101)));
        Assert.Equal(["city", "name"], tooLong.Keys);
        Assert.Equal([CityMessage], tooLong["city"]);
        Assert.Equal([NameMessage], tooLong["name"]);
        await AssertNothingWrittenAsync(factory);

        // One character over each limit as typed, exactly at it once the inner spaces are reduced.
        var name = new string('N', 100) + "  " + new string('M', 99);
        var city = new string('G', 50) + "  " + new string('H', 49);
        var response = await PostCreateAsync(client, name, "100123456", city);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var stored = Assert.Single(await ClientsAsync(factory));
        Assert.Equal(200, stored.Name.Length);
        Assert.Equal(100, stored.City.Length);
    }

    [Theory]
    [InlineData("šabac  trans")]
    [InlineData(" ŠABAC TRANS ")]
    [InlineData("S\u030Cabac Trans")] // the accent as a separate character
    [InlineData("s\u030Cabac  trans")]
    public async Task Same_name_in_another_letter_case_or_spacing_is_refused_with_the_stored_name(string name)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedClientAsync(factory, "Šabac Trans", "111");
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        await AssertApiErrorAsync(
            await PostCreateAsync(client, name, "222"),
            HttpStatusCode.BadRequest, NameTaken, "Klijent Šabac Trans već postoji.");

        Assert.Single(await ClientsAsync(factory));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Theory]
    [InlineData("Šabac Trans doo")]
    [InlineData("Sabac Trans")]
    [InlineData("ŠabacTrans")]
    public async Task Different_name_is_accepted(string name)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedClientAsync(factory, "Šabac Trans", "111");
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        Assert.Equal(HttpStatusCode.Created, (await PostCreateAsync(client, name, "222")).StatusCode);
    }

    [Theory]
    [InlineData("100-123.456", "100123456")]
    [InlineData("100-123.456", "100/123 456")]
    [InlineData("ATU 12345678", "atu12345678")]
    public async Task Same_tax_number_in_another_spelling_is_refused_with_the_stored_number_and_name(string stored, string sent)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedClientAsync(factory, "Metalac", stored);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        await AssertApiErrorAsync(
            await PostCreateAsync(client, "Drugi", sent),
            HttpStatusCode.BadRequest, TaxNumberTaken, $"Klijent sa PIB-om {stored} već postoji: Metalac.");

        Assert.Single(await ClientsAsync(factory));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Fact]
    public async Task Inactive_client_still_holds_its_name_and_tax_number_and_the_message_says_it_is_inactive()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedClientAsync(factory, "Metalac", "111", isActive: false);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        await AssertApiErrorAsync(
            await PostCreateAsync(client, "metalac", "222"),
            HttpStatusCode.BadRequest,
            NameTaken,
            "Klijent Metalac već postoji. Neaktivan je. Obratite se administratoru da ga ponovo aktivira.");
        await AssertApiErrorAsync(
            await PostCreateAsync(client, "Drugi", "1-1-1"),
            HttpStatusCode.BadRequest,
            TaxNumberTaken,
            "Klijent sa PIB-om 111 već postoji: Metalac. Neaktivan je. Obratite se administratoru da ga ponovo aktivira.");
        Assert.Single(await ClientsAsync(factory));
    }

    [Fact]
    public async Task Tax_number_error_comes_first_when_the_name_is_taken_too_by_the_same_or_another_client()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedClientAsync(factory, "Metalac", "111");
        await SeedClientAsync(factory, "Bor Trans", "222");
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        await AssertApiErrorAsync(
            await PostCreateAsync(client, "Metalac", "111"),
            HttpStatusCode.BadRequest, TaxNumberTaken, "Klijent sa PIB-om 111 već postoji: Metalac.");
        await AssertApiErrorAsync(
            await PostCreateAsync(client, "Metalac", "222"),
            HttpStatusCode.BadRequest, TaxNumberTaken, "Klijent sa PIB-om 222 već postoji: Bor Trans.");
        // With the tax number corrected, the next save reports the name.
        await AssertApiErrorAsync(
            await PostCreateAsync(client, "Metalac", "333"),
            HttpStatusCode.BadRequest, NameTaken, "Klijent Metalac već postoji.");
    }

    [Theory]
    [InlineData("Šabac Trans", "111", "šabac  trans", "222", NameTaken)]
    [InlineData("\u0160abac Trans", "111", "S\u030Cabac Trans", "222", NameTaken)]
    [InlineData("Prvi", "100-123.456", "Drugi", "100/123 456", TaxNumberTaken)]
    // SQLite reports only one of the two indexes; the loser still gets the tax number error.
    [InlineData("Šabac Trans", "100-123.456", "šabac trans", "100123456", TaxNumberTaken)]
    public async Task Of_two_simultaneous_creates_one_succeeds_and_the_other_gets_the_matching_code(
        string firstName,
        string firstTaxNumber,
        string secondName,
        string secondTaxNumber,
        string expectedCode)
    {
        await using var factory = await CreateFactoryAsync();
        using var firstClient = await SignInNewUserAsync(factory, UserRoles.Operator);
        using var secondClient = await SignInNewUserAsync(factory, UserRoles.Administrator, "drugi");
        var firstToken = await GetTokenAsync(firstClient);
        var secondToken = await GetTokenAsync(secondClient);

        // Both requests pass the check, which runs before the transaction, before either
        // transaction begins: only the unique indexes can stop the second insert.
        factory.TransactionBarrier.Arm(participantCount: 2);
        var responses = await Task.WhenAll(
            PostCreateAsync(firstClient, firstName, firstTaxNumber, token: firstToken),
            PostCreateAsync(secondClient, secondName, secondTaxNumber, token: secondToken));

        Assert.True(factory.TransactionBarrier.Released);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        var stored = Assert.Single(await ClientsAsync(factory));
        await AssertApiErrorAsync(
            responses.Single(response => response.StatusCode != HttpStatusCode.Created),
            HttpStatusCode.BadRequest,
            expectedCode,
            expectedCode == NameTaken
                ? $"Klijent {stored.Name} već postoji."
                : $"Klijent sa PIB-om {stored.TaxNumber} već postoji: {stored.Name}.");
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.DoesNotContain(
            factory.LoggerProvider.Records,
            record => record.Level >= LogLevel.Error
                && record.Category.EndsWith("ApiExceptionHandler", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Failed_audit_write_after_the_client_insert_rolls_the_client_back()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        // The trigger fires only when the client row already exists in the same transaction.
        await using (await ExecuteOnOwnConnectionAsync(
            factory.DatabasePath,
            "CREATE TRIGGER FailAuditAfterClientInsert BEFORE INSERT ON AuditEntries "
            + "WHEN NEW.EntityType = 'Client' AND EXISTS (SELECT 1 FROM Clients WHERE CAST(Id AS TEXT) = NEW.EntityId) "
            + $"BEGIN SELECT RAISE(ABORT, '{AuditFailureMessage}'); END;"))
        {
        }

        var response = await PostCreateAsync(client, "Metalac", "100123456");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains(
            factory.LoggerProvider.Records,
            record => record.Exception?.ToString().Contains(AuditFailureMessage, StringComparison.Ordinal) == true);
        await AssertNothingWrittenAsync(factory);
    }

    [Fact]
    public async Task Database_that_stays_locked_returns_database_busy_and_a_later_save_succeeds()
    {
        await using var factory = await CreateFactoryAsync(busyTimeoutSeconds: 1);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var token = await GetTokenAsync(client);

        await using (await ExecuteOnOwnConnectionAsync(factory.DatabasePath, "BEGIN IMMEDIATE;"))
        {
            await AssertApiErrorAsync(
                await PostCreateAsync(client, "Metalac", "100123456", token: token),
                HttpStatusCode.ServiceUnavailable,
                "DATABASE_BUSY",
                "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.");
        }

        await AssertNothingWrittenAsync(factory);
        Assert.Equal(
            HttpStatusCode.Created,
            (await PostCreateAsync(client, "Metalac", "100123456", token: token)).StatusCode);
    }

    private static async Task AssertNothingWrittenAsync(AuthenticationWebApplicationFactory factory)
    {
        Assert.Empty(await ClientsAsync(factory));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }
}
