using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using TransportManager.Api.Domain;
using TransportManager.Api.Tests.Infrastructure;
using static TransportManager.Api.Tests.Controllers.CityTestSupport;
using static TransportManager.Api.Tests.Controllers.ClientTestSupport;

namespace TransportManager.Api.Tests.Controllers;

public sealed class CityCreateTests
{
    private const string NameMessage = "Naziv je obavezan i može imati najviše 100 karaktera.";
    private const string PostalCodeMessage =
        "Poštanski broj je obavezan, može imati najviše 12 karaktera, može sadržati samo latinična slova A–Z, cifre, razmake i znak - i mora imati bar jednu cifru.";
    private const string CountryMessage = "Izaberite državu.";
    private const string Taken = "CITY_TAKEN";
    private const string BorTakenMessage = "Grad Bor (19210, Srbija) već postoji.";
    private const string AuditFailureMessage = "Injected audit write failure after the city insert.";

    [Theory]
    [InlineData(UserRoles.Operator)]
    [InlineData(UserRoles.Administrator)]
    public async Task Operator_and_administrator_get_201_with_the_normalized_city_and_a_location_that_resolves(string role)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, role);
        var czechia = await CountryIdAsync(factory, "CZ");

        var response = await PostCityAsync(client, "  Češke   Budjejovice ", " 110 00 ", czechia);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        AssertNoStore(response);
        using var body = await ReadJsonAsync(response);
        var created = body.RootElement;
        Assert.Equal(
            ["id", "name", "postalCode", "country", "isActive", "version"],
            created.EnumerateObject().Select(property => property.Name));
        Assert.Equal("Češke Budjejovice", created.GetProperty("name").GetString());
        Assert.Equal("110 00", created.GetProperty("postalCode").GetString());
        Assert.Equal(czechia, created.GetProperty("country").GetProperty("id").GetInt32());
        Assert.Equal("Češka", created.GetProperty("country").GetProperty("name").GetString());
        Assert.True(created.GetProperty("isActive").GetBoolean());
        Assert.Equal(1, created.GetProperty("version").GetInt32());

        var id = created.GetProperty("id").GetInt32();
        Assert.NotNull(response.Headers.Location);
        Assert.EndsWith($"/api/cities/{id}", response.Headers.Location.ToString(), StringComparison.Ordinal);
        using var read = await ReadJsonAsync(await client.GetAsync(response.Headers.Location));
        Assert.Equal(created.GetRawText(), read.RootElement.GetRawText());

        var stored = Assert.Single(await CitiesAsync(factory));
        Assert.Equal("ČEŠKE BUDJEJOVICE", stored.NameKey);
        Assert.Equal("11000", stored.PostalCodeKey);
        Assert.Equal(47, (await MigrationTestDatabase.CountriesAsync(factory.DatabasePath)).Count);
    }

    [Fact]
    public async Task Create_writes_one_audit_entry_with_every_field_and_the_full_city_as_its_key()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var serbia = await CountryIdAsync(factory, "RS");

        using var created = await ReadJsonAsync(await PostCityAsync(client, "Bor", "19210", serbia));

        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal("CityCreated", entry.Operation);
        Assert.Equal("City", entry.EntityType);
        Assert.Equal(
            created.RootElement.GetProperty("id").GetInt32().ToString(CultureInfo.InvariantCulture),
            entry.EntityId);
        Assert.Equal("Bor (19210, Srbija)", entry.EntityKey);
        Assert.Equal("SignedInUser", entry.ActorType);
        Assert.Equal("korisnik", entry.ActorName);
        Assert.False(string.IsNullOrEmpty(entry.ActorUserId));
        using var changes = JsonDocument.Parse(entry.Changes);
        Assert.Equal(
            ["Name", "PostalCode", "Country", "IsActive"],
            changes.RootElement.EnumerateObject().Select(property => property.Name));
        Assert.All(
            changes.RootElement.EnumerateObject(),
            change => Assert.Equal(JsonValueKind.Null, change.Value.GetProperty("Old").ValueKind));
        Assert.Equal("Bor", changes.RootElement.GetProperty("Name").GetProperty("New").GetString());
        Assert.Equal("19210", changes.RootElement.GetProperty("PostalCode").GetProperty("New").GetString());
        Assert.Equal(
            $$"""{"Id":{{serbia}},"Name":"Srbija"}""",
            changes.RootElement.GetProperty("Country").GetProperty("New").GetRawText());
        Assert.True(changes.RootElement.GetProperty("IsActive").GetProperty("New").GetBoolean());
    }

    [Fact]
    public async Task Separate_accents_in_the_name_are_saved_returned_and_audited_as_one_character()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PostCityAsync(client, "S\u030Cabac", "15000", await CountryIdAsync(factory, "RS"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var created = await ReadJsonAsync(response);
        Assert.Equal("\u0160abac", created.RootElement.GetProperty("name").GetString());
        var stored = Assert.Single(await CitiesAsync(factory));
        Assert.Equal("\u0160abac", stored.Name);
        Assert.Equal("\u0160ABAC", stored.NameKey);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal("\u0160abac (15000, Srbija)", entry.EntityKey);
        using var changes = JsonDocument.Parse(entry.Changes);
        Assert.Equal("\u0160abac", changes.RootElement.GetProperty("Name").GetProperty("New").GetString());
    }

    [Theory]
    [InlineData("S\u030Cabac")]
    [InlineData("s\u030Cabac")]
    public async Task Name_pasted_with_a_separate_accent_is_refused_as_a_repeated_city(string name)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedCityAsync(factory, "\u0160abac", "15000");
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        await AssertApiErrorAsync(
            await PostCityAsync(client, name, "15000", await CountryIdAsync(factory, "RS")),
            HttpStatusCode.BadRequest, Taken, "Grad \u0160abac (15000, Srbija) već postoji.");

        Assert.Single(await CitiesAsync(factory));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Fact]
    public async Task Name_that_cannot_be_converted_to_one_character_letters_is_saved_as_typed()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PostCityAsync(client, "Bor\uFFFE", "19210", await CountryIdAsync(factory, "RS"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("Bor\uFFFE", Assert.Single(await CitiesAsync(factory)).Name);
    }

    [Fact]
    public async Task Viewer_restricted_and_anonymous_callers_are_refused_with_an_empty_reply_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        using var viewer = await SignInNewUserAsync(factory, UserRoles.Viewer, "posmatrac");
        using var restricted = await SignInNewUserAsync(factory, UserRoles.Operator, "privremeni", mustChangePassword: true);
        using var anonymous = factory.CreateHttpsClient();
        var serbia = await CountryIdAsync(factory, "RS");

        await AssertEmptyAsync(await PostCityAsync(viewer, "Bor", "19210", serbia), HttpStatusCode.Forbidden);
        await AssertEmptyAsync(await PostCityAsync(restricted, "Bor", "19210", serbia), HttpStatusCode.Forbidden);
        await AssertEmptyAsync(await PostCityAsync(anonymous, "Bor", "19210", serbia), HttpStatusCode.Unauthorized);
        await AssertNothingWrittenAsync(factory);
    }

    [Fact]
    public async Task Missing_anti_forgery_header_is_refused_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PostCityAsync(
            client,
            JsonContent.Create(new { name = "Bor", postalCode = "19210", countryId = await CountryIdAsync(factory, "RS") }),
            includeToken: false);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertNothingWrittenAsync(factory);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"name":null,"postalCode":"","countryId":null}""")]
    [InlineData("""{"name":"   ","postalCode":"   "}""")]
    public async Task Missing_or_blank_fields_each_report_their_message_once(string json)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var errors = await ReadValidationErrorsAsync(
            await PostCityAsync(client, new StringContent(json, Encoding.UTF8, "application/json")));

        Assert.Equal(["countryId", "name", "postalCode"], errors.Keys);
        Assert.Equal([CountryMessage], errors["countryId"]);
        Assert.Equal([NameMessage], errors["name"]);
        Assert.Equal([PostalCodeMessage], errors["postalCode"]);
        await AssertNothingWrittenAsync(factory);
    }

    [Theory]
    [InlineData("1234567890123")] // 13 characters
    [InlineData("ABC")] // no digit
    [InlineData("-")] // no digit
    [InlineData("А1000")] // Cyrillic letter that looks like A
    [InlineData("Š1000")]
    [InlineData("١٢٣")] // digits, but not 0-9
    [InlineData("19.210")]
    [InlineData("19/210")]
    [InlineData("19\t210")]
    public async Task Postal_code_outside_the_rules_is_a_field_error_and_nothing_is_saved(string postalCode)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var errors = await ReadValidationErrorsAsync(
            await PostCityAsync(client, "Bor", postalCode, await CountryIdAsync(factory, "RS")));

        var error = Assert.Single(errors);
        Assert.Equal("postalCode", error.Key);
        Assert.Equal([PostalCodeMessage], error.Value);
        await AssertNothingWrittenAsync(factory);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("  123456789012  ")] // exactly 12 after trimming
    [InlineData("110 00")]
    [InlineData("sw1a 1AA")]
    [InlineData("LV-1010")]
    public async Task Postal_code_within_the_rules_is_stored_as_typed(string postalCode)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PostCityAsync(client, "Bor", postalCode, await CountryIdAsync(factory, "RS"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(postalCode.Trim(), Assert.Single(await CitiesAsync(factory)).PostalCode);
    }

    [Fact]
    public async Task Name_is_limited_to_100_characters_after_whitespace_normalization()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var serbia = await CountryIdAsync(factory, "RS");

        var tooLong = await ReadValidationErrorsAsync(await PostCityAsync(client, new string('N', 101), "19210", serbia));
        Assert.Equal([NameMessage], Assert.Single(tooLong).Value);
        await AssertNothingWrittenAsync(factory);

        // One character over the limit as typed, exactly at it once the inner spaces are reduced.
        var name = new string('N', 50) + "  " + new string('M', 49);
        Assert.Equal(HttpStatusCode.Created, (await PostCityAsync(client, name, "19210", serbia)).StatusCode);
        Assert.Equal(100, Assert.Single(await CitiesAsync(factory)).Name.Length);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(999999)]
    public async Task Unknown_country_is_country_not_found_and_nothing_is_saved(int countryId)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        await AssertApiErrorAsync(
            await PostCityAsync(client, "Bor", "19210", countryId),
            HttpStatusCode.NotFound, "COUNTRY_NOT_FOUND", "Država nije pronađena.");

        await AssertNothingWrittenAsync(factory);
    }

    [Theory]
    [InlineData("bor", "19 210")]
    [InlineData("bor", "19-210")]
    [InlineData(" BOR ", "19210")]
    [InlineData("Bor", "19210")]
    public async Task Same_city_in_another_spelling_is_refused_with_the_stored_data(string name, string postalCode)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedCityAsync(factory, "Bor", "19210");
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        await AssertApiErrorAsync(
            await PostCityAsync(client, name, postalCode, await CountryIdAsync(factory, "RS")),
            HttpStatusCode.BadRequest, Taken, BorTakenMessage);

        Assert.Single(await CitiesAsync(factory));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Theory]
    [InlineData("Čačak", "32000", "čačak", "32000")] // Serbian letters
    [InlineData("Novi Sad", "SW1A 1AA", "novi  sad", "sw1a-1aa")] // letters in the code, inner spaces in the name
    public async Task Letter_case_and_inner_spaces_do_not_make_another_city(
        string storedName, string storedCode, string name, string postalCode)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedCityAsync(factory, storedName, storedCode);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        await AssertApiErrorAsync(
            await PostCityAsync(client, name, postalCode, await CountryIdAsync(factory, "RS")),
            HttpStatusCode.BadRequest, Taken, $"Grad {storedName} ({storedCode}, Srbija) već postoji.");
    }

    [Theory]
    [InlineData("Bor", "19211", "RS")] // the same name with another code
    [InlineData("Brestovac", "19210", "RS")] // the same code with another name
    [InlineData("Bor", "19210", "BG")] // the same name and code in another country
    [InlineData("Bór", "19210", "RS")] // an accent makes another letter
    public async Task City_that_differs_in_one_of_the_three_is_accepted(string name, string postalCode, string countryCode)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedCityAsync(factory, "Bor", "19210");
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PostCityAsync(client, name, postalCode, await CountryIdAsync(factory, countryCode));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(2, (await CitiesAsync(factory)).Count);
    }

    [Theory]
    [InlineData("Bor", "19210", "bor", "19-210")]
    [InlineData("\u0160abac", "15000", "S\u030Cabac", "15000")]
    public async Task Of_two_simultaneous_creates_one_succeeds_and_the_other_gets_city_taken(
        string firstName, string firstCode, string secondName, string secondCode)
    {
        await using var factory = await CreateFactoryAsync();
        using var firstClient = await SignInNewUserAsync(factory, UserRoles.Operator);
        using var secondClient = await SignInNewUserAsync(factory, UserRoles.Administrator, "drugi");
        var firstToken = await GetTokenAsync(firstClient);
        var secondToken = await GetTokenAsync(secondClient);
        var serbia = await CountryIdAsync(factory, "RS");

        // Both requests pass the check, which runs before the transaction, before either
        // transaction begins: only the unique index can stop the second insert.
        factory.TransactionBarrier.Arm(participantCount: 2);
        var responses = await Task.WhenAll(
            PostCityAsync(firstClient, firstName, firstCode, serbia, firstToken),
            PostCityAsync(secondClient, secondName, secondCode, serbia, secondToken));

        Assert.True(factory.TransactionBarrier.Released);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        var stored = Assert.Single(await CitiesAsync(factory));
        await AssertApiErrorAsync(
            responses.Single(response => response.StatusCode != HttpStatusCode.Created),
            HttpStatusCode.BadRequest, Taken, $"Grad {stored.Name} ({stored.PostalCode}, Srbija) već postoji.");
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.DoesNotContain(
            factory.LoggerProvider.Records,
            record => record.Level >= LogLevel.Error
                && record.Category.EndsWith("ApiExceptionHandler", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Failed_audit_write_after_the_city_insert_rolls_the_city_back()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var serbia = await CountryIdAsync(factory, "RS");
        // The trigger fires only when the city row already exists in the same transaction.
        await using (await ExecuteOnOwnConnectionAsync(
            factory.DatabasePath,
            "CREATE TRIGGER FailAuditAfterCityInsert BEFORE INSERT ON AuditEntries "
            + "WHEN NEW.EntityType = 'City' AND EXISTS (SELECT 1 FROM Cities WHERE CAST(Id AS TEXT) = NEW.EntityId) "
            + $"BEGIN SELECT RAISE(ABORT, '{AuditFailureMessage}'); END;"))
        {
        }

        var response = await PostCityAsync(client, "Bor", "19210", serbia);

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
        var serbia = await CountryIdAsync(factory, "RS");

        await using (await ExecuteOnOwnConnectionAsync(factory.DatabasePath, "BEGIN IMMEDIATE;"))
        {
            await AssertApiErrorAsync(
                await PostCityAsync(client, "Bor", "19210", serbia, token),
                HttpStatusCode.ServiceUnavailable,
                "DATABASE_BUSY",
                "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.");
        }

        await AssertNothingWrittenAsync(factory);
        Assert.Equal(HttpStatusCode.Created, (await PostCityAsync(client, "Bor", "19210", serbia, token)).StatusCode);
    }

    [Fact]
    public async Task Country_that_a_city_uses_cannot_be_deleted_from_the_database()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedCityAsync(factory, "Bor", "19210");

        await using var connection = await ExecuteOnOwnConnectionAsync(factory.DatabasePath, "PRAGMA foreign_keys = ON;");
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Countries WHERE Code = 'RS';";
        var exception = await Assert.ThrowsAsync<SqliteException>(() => command.ExecuteNonQueryAsync());

        Assert.Equal(19, exception.SqliteErrorCode);
        Assert.Single(await CitiesAsync(factory));
    }

    private static async Task AssertNothingWrittenAsync(AuthenticationWebApplicationFactory factory)
    {
        Assert.Empty(await CitiesAsync(factory));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }
}
