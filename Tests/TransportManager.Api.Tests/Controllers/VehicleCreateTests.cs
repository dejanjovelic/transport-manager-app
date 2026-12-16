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
using TransportManager.Api.Services.Validation;
using TransportManager.Api.Startup;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Controllers;

// The OperatorOrAdministrator policy itself is covered in DriverCreateTests; here it guards the
// vehicle endpoint.
public sealed class VehicleCreateTests
{
    private const string Password = "Privremena1!";
    private const string Username = "korisnik";

    private const string PlateMessage =
        "Registarska oznaka je obavezna, mora imati od 2 do 15 karaktera i može sadržati samo latinična slova (uključujući Č, Ć, Đ, Š, Ž), cifre, razmake i crtice.";
    private const string MakeMessage = "Marka je obavezna i može imati najviše 50 karaktera.";
    private const string ModelMessage = "Model je obavezan i može imati najviše 50 karaktera.";
    private const string StartingMileageMessage = "Početna kilometraža je obavezna i mora biti ceo broj od 0 do 9.999.999.";
    private const string ConsumptionNormMessage =
        "Normativ potrošnje mora biti veći od 0 i najviše 100 l/100 km, sa najviše jednom decimalom.";

    private const string AuditFailureMessage = "Injected audit write failure after the vehicle insert.";

    [Theory]
    [InlineData(UserRoles.Operator)]
    [InlineData(UserRoles.Administrator)]
    public async Task Operator_and_administrator_get_201_with_the_new_vehicle_and_a_location_that_resolves(string role)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, role);

        var response = await PostCreateAsync(client, ValidRequest());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        AssertNoStore(response);
        using var body = await ReadJsonAsync(response);
        var created = body.RootElement;
        Assert.Equal(
            [
                "id", "plate", "make", "model", "startingMileage", "estimatedMileage", "registrationExpiresOn",
                "registrationExpiryWarning", "nextInspectionOn", "nextInspectionWarning", "consumptionNorm", "status",
                "currentDriver", "isActive", "deactivation", "version"
            ],
            created.EnumerateObject().Select(property => property.Name));
        Assert.Equal("BG 253-KL", created.GetProperty("plate").GetString());
        Assert.Equal("Iveco", created.GetProperty("make").GetString());
        Assert.Equal("Daily", created.GetProperty("model").GetString());
        Assert.Equal(125000, created.GetProperty("startingMileage").GetInt32());
        Assert.Equal(125000, created.GetProperty("estimatedMileage").GetInt32());
        Assert.Equal("2099-12-20", created.GetProperty("registrationExpiresOn").GetString());
        Assert.Equal("none", created.GetProperty("registrationExpiryWarning").GetString());
        Assert.Equal("2099-06-01", created.GetProperty("nextInspectionOn").GetString());
        Assert.Equal("none", created.GetProperty("nextInspectionWarning").GetString());
        Assert.Equal(32.5m, created.GetProperty("consumptionNorm").GetDecimal());
        Assert.Equal("AVAILABLE", created.GetProperty("status").GetString());
        Assert.True(created.GetProperty("isActive").GetBoolean());
        Assert.Equal(JsonValueKind.Null, created.GetProperty("deactivation").ValueKind);
        Assert.Equal(1, created.GetProperty("version").GetInt32());

        var id = created.GetProperty("id").GetInt32();
        var location = response.Headers.Location;
        Assert.NotNull(location);
        Assert.EndsWith($"/api/vehicles/{id}", location.ToString(), StringComparison.Ordinal);

        var read = await client.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(created.GetRawText(), (await ReadJsonAsync(read)).RootElement.GetRawText());

        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.Equal(id, stored.Id);
        Assert.Equal("BG 253-KL", stored.RegistrationPlate);
        // The key the database computed is the one the service compares with.
        Assert.Equal("BG253KL", stored.RegistrationPlateKey);
        Assert.Equal(VehiclePlate.Key(stored.RegistrationPlate), stored.RegistrationPlateKey);
        Assert.Equal(VehicleStatusCodes.Available, stored.Status.Code);
        Assert.True(stored.IsActive);
        Assert.Equal(1, stored.Version);
        Assert.Null(stored.DeactivationReason);
        Assert.Null(stored.DeactivatedAtUtc);
    }

    [Fact]
    public async Task Viewer_reads_a_vehicle_by_identifier()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, "NS 101-AB");
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        var response = await client.GetAsync($"/api/vehicles/{vehicle.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(vehicle.Id, body.RootElement.GetProperty("id").GetInt32());
        Assert.Equal("NS 101-AB", body.RootElement.GetProperty("plate").GetString());
    }

    [Fact]
    public async Task Unknown_identifier_returns_vehicle_not_found()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedVehicleAsync(factory, "NS 101-AB");
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        var response = await client.GetAsync("/api/vehicles/999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "VEHICLE_NOT_FOUND", "Vozilo nije pronađeno.");
    }

    [Fact]
    public async Task Identifier_that_is_not_a_whole_number_is_an_unknown_api_path()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        var response = await client.GetAsync("/api/vehicles/abc");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        AssertNoStore(response);
    }

    [Fact]
    public async Task Viewer_gets_an_empty_403_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        var response = await PostCreateAsync(client, ValidRequest());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        AssertNoStore(response);
        await AssertNothingWrittenAsync(factory);
    }

    [Fact]
    public async Task Restricted_session_gets_an_empty_403_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedUserAsync(factory, "privremeni", [UserRoles.Administrator], mustChangePassword: true);
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, "privremeni");

        var response = await PostCreateAsync(client, ValidRequest());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        await AssertNothingWrittenAsync(factory);
    }

    [Fact]
    public async Task Anonymous_request_gets_an_empty_401_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = factory.CreateHttpsClient();

        var response = await PostCreateAsync(client, ValidRequest());
        var read = await client.GetAsync("/api/vehicles/1");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, read.StatusCode);
        await AssertNothingWrittenAsync(factory);
    }

    [Fact]
    public async Task Missing_or_invalid_antiforgery_token_returns_400_and_writes_nothing()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var missing = await PostCreateAsync(client, ValidRequest(), includeToken: false);
        var invalid = await PostCreateAsync(client, ValidRequest(), token: "neispravan-token");

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await AssertNothingWrittenAsync(factory);
    }

    [Theory]
    [InlineData("bg 253-kl", "BG 253-KL")]
    [InlineData("ča 123-ab", "ČA 123-AB")]
    [InlineData("W-12345A", "W-12345A")]
    [InlineData("  bg   253 -  kl\t", "BG 253 - KL")]
    // Every Serbian letter, in lower case, becomes its upper-case form.
    [InlineData("čćđ šž-1", "ČĆĐ ŠŽ-1")]
    public async Task Plate_is_trimmed_collapsed_uppercased_with_serbian_casing_and_stored_and_returned(
        string plate,
        string expected)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var request = ValidRequest();
        request["plate"] = plate;

        var response = await PostCreateAsync(client, request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(expected, body.RootElement.GetProperty("plate").GetString());
        Assert.Equal(expected, Assert.Single(await VehiclesAsync(factory)).RegistrationPlate);
        Assert.Equal(expected, Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services)).EntityKey);
    }

    public static TheoryData<string, bool> PlateBoundaries() => new()
    {
        { "A", false },
        { "A1", true },
        { "1", false },
        { "ABCDEFGHIJ12345", true },
        { "ABCDEFGHIJ123456", false },
        // 16 characters typed, 15 once the double space is collapsed.
        { "ABCDEFG  1234567", true },
        // Spaces and hyphens only.
        { "- -", false },
        { "--", false },
        { " - - ", false },
        // Characters outside the agreed set.
        { "BG_253", false },
        { "BG.253", false },
        { "BG 253/KL", false },
        { "BG 253 Ä", false },
        // Cyrillic letters that look like Latin ones, and a non-ASCII digit.
        { "ВG 253", false },
        { "BG ٣٥", false },
        // C with a separate combining caron is not the letter Č.
        { "ČA 1", false }
    };

    [Theory]
    [MemberData(nameof(PlateBoundaries))]
    public async Task Plate_format_is_checked_after_normalization(string plate, bool accepted)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var request = ValidRequest();
        request["plate"] = plate;

        var response = await PostCreateAsync(client, request);

        if (accepted)
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            Assert.Single(await VehiclesAsync(factory));
        }
        else
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var errors = await ReadValidationErrorsAsync(response);
            Assert.Equal(["plate"], errors.Keys);
            Assert.Equal([PlateMessage], errors["plate"]);
            await AssertNothingWrittenAsync(factory);
        }
    }

    [Theory]
    [InlineData("bg253kl")]
    [InlineData("BG 253 KL")]
    [InlineData("BG-253-KL")]
    [InlineData("  bg 253-kl ")]
    [InlineData("B-G2 5 3K-L")]
    public async Task Plate_that_matches_an_existing_one_without_spaces_and_hyphens_is_taken(string plate)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        Assert.Equal(HttpStatusCode.Created, (await PostCreateAsync(client, ValidRequest())).StatusCode);
        var request = ValidRequest();
        request["plate"] = plate;

        var response = await PostCreateAsync(client, request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(
            response,
            "VEHICLE_PLATE_TAKEN",
            "Vozilo sa registarskom oznakom BG 253-KL već postoji.");
        Assert.Single(await VehiclesAsync(factory));
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Theory]
    [InlineData("ČA 123-AB", "ča123ab", true)]
    [InlineData("ČA 123-AB", "Ča 123 Ab", true)]
    [InlineData("ĐŽ-ŠĆ 1", "đž šć-1", true)]
    // Serbian letters are distinct from their base letters, so these are different plates.
    [InlineData("ČA 123-AB", "CA 123-AB", false)]
    [InlineData("ŠĆ 1", "SC 1", false)]
    [InlineData("ĐA 1", "DA 1", false)]
    public async Task Plate_comparison_holds_for_serbian_letters(string existing, string plate, bool taken)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var first = ValidRequest();
        first["plate"] = existing;
        Assert.Equal(HttpStatusCode.Created, (await PostCreateAsync(client, first)).StatusCode);
        var request = ValidRequest();
        request["plate"] = plate;

        var response = await PostCreateAsync(client, request);

        if (taken)
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            await AssertApiErrorAsync(
                response,
                "VEHICLE_PLATE_TAKEN",
                $"Vozilo sa registarskom oznakom {existing} već postoji.");
            Assert.Single(await VehiclesAsync(factory));
        }
        else
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            Assert.Equal(2, (await VehiclesAsync(factory)).Count);
        }
    }

    // The two spellings normalize to different stored plates, so the message shows which plate it
    // names: the loser must name the plate that the winner stored, exactly as the ordinary check
    // does for a later duplicate.
    [Fact]
    public async Task Concurrent_creates_of_one_plate_produce_one_201_and_one_plate_taken_naming_the_stored_plate()
    {
        await using var factory = await CreateFactoryAsync();
        using var firstClient = await SignInNewUserAsync(factory, UserRoles.Operator);
        await SeedUserAsync(factory, "drugi", [UserRoles.Administrator]);
        using var secondClient = factory.CreateHttpsClient();
        await SignInAsync(secondClient, "drugi");
        var firstToken = await GetTokenAsync(firstClient);
        var secondToken = await GetTokenAsync(secondClient);
        var firstRequest = ValidRequest();
        firstRequest["plate"] = "BG 253-KL";
        var secondRequest = ValidRequest();
        secondRequest["plate"] = "bg-253 kl";

        // Both requests pass the plate check, which runs before the transaction, before either
        // transaction begins: only the unique index can stop the second insert.
        factory.TransactionBarrier.Arm(participantCount: 2);
        var responses = await Task.WhenAll(
            PostCreateAsync(firstClient, firstRequest, firstToken),
            PostCreateAsync(secondClient, secondRequest, secondToken));

        Assert.True(factory.TransactionBarrier.Released);
        Assert.Equal(
            [HttpStatusCode.Created, HttpStatusCode.BadRequest],
            responses.Select(response => response.StatusCode).Order());
        var winner = responses.Single(response => response.StatusCode == HttpStatusCode.Created);
        using var winnerBody = await ReadJsonAsync(winner);
        var winnerPlate = winnerBody.RootElement.GetProperty("plate").GetString();
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.Equal(stored.RegistrationPlate, winnerPlate);
        var expectedMessage = $"Vozilo sa registarskom oznakom {stored.RegistrationPlate} već postoji.";
        await AssertApiErrorAsync(
            responses.Single(response => response.StatusCode == HttpStatusCode.BadRequest),
            "VEHICLE_PLATE_TAKEN",
            expectedMessage);
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.DoesNotContain(
            factory.LoggerProvider.Records,
            record => record.Level >= Microsoft.Extensions.Logging.LogLevel.Error
                && record.Category.EndsWith("ApiExceptionHandler", StringComparison.Ordinal));

        // The ordinary check, for a third spelling, gives the same code and message.
        var later = ValidRequest();
        later["plate"] = "BG253KL";
        var laterResponse = await PostCreateAsync(firstClient, later);
        Assert.Equal(HttpStatusCode.BadRequest, laterResponse.StatusCode);
        await AssertApiErrorAsync(laterResponse, "VEHICLE_PLATE_TAKEN", expectedMessage);
    }

    [Fact]
    public async Task Every_invalid_field_is_reported_at_once_under_its_camel_case_key_with_its_serbian_message()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PostCreateAsync(client, new Dictionary<string, object?>
        {
            ["plate"] = "A",
            ["make"] = "   ",
            ["model"] = new string('M', 51),
            ["startingMileage"] = -5,
            ["registrationExpiresOn"] = null,
            ["nextInspectionOn"] = null,
            ["consumptionNorm"] = 0
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        var errors = await ReadValidationErrorsAsync(response);
        Assert.Equal(["consumptionNorm", "make", "model", "plate", "startingMileage"], errors.Keys);
        Assert.Equal([ConsumptionNormMessage], errors["consumptionNorm"]);
        Assert.Equal([MakeMessage], errors["make"]);
        Assert.Equal([ModelMessage], errors["model"]);
        Assert.Equal([PlateMessage], errors["plate"]);
        Assert.Equal([StartingMileageMessage], errors["startingMileage"]);
        await AssertNothingWrittenAsync(factory);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"plate":null,"make":"","model":" ","startingMileage":null}""")]
    public async Task Missing_required_fields_report_only_their_message_and_the_optional_ones_nothing(string json)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PostCreateAsync(client, new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = await ReadValidationErrorsAsync(response);
        Assert.Equal(["make", "model", "plate", "startingMileage"], errors.Keys);
        Assert.Equal([MakeMessage], errors["make"]);
        Assert.Equal([ModelMessage], errors["model"]);
        Assert.Equal([PlateMessage], errors["plate"]);
        Assert.Equal([StartingMileageMessage], errors["startingMileage"]);
        await AssertNothingWrittenAsync(factory);
    }

    public static TheoryData<string, object?, bool> FieldBoundaries() => new()
    {
        { "startingMileage", 0, true },
        { "startingMileage", 9_999_999, true },
        { "startingMileage", -1, false },
        { "startingMileage", -5, false },
        { "startingMileage", 10_000_000, false },
        { "startingMileage", 12_345_678, false },
        { "consumptionNorm", null, true },
        { "consumptionNorm", 0.1m, true },
        { "consumptionNorm", 32.5m, true },
        { "consumptionNorm", 100m, true },
        { "consumptionNorm", 100.0m, true },
        { "consumptionNorm", 0m, false },
        { "consumptionNorm", -1m, false },
        { "consumptionNorm", 32.55m, false },
        { "consumptionNorm", 0.05m, false },
        { "consumptionNorm", 100.1m, false },
        { "consumptionNorm", 150m, false },
        { "make", new string('M', 50), true },
        { "make", new string('M', 51), false },
        // 51 characters typed, 50 once the double space is collapsed.
        { "make", new string('M', 25) + "  " + new string('M', 24), true },
        { "model", new string('D', 50), true },
        { "model", new string('D', 51), false }
    };

    [Theory]
    [MemberData(nameof(FieldBoundaries))]
    public async Task Field_limits_hold_at_their_exact_boundaries(string field, object? value, bool accepted)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var request = ValidRequest();
        request[field] = value;

        var response = await PostCreateAsync(client, request);

        if (accepted)
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            Assert.Single(await VehiclesAsync(factory));
        }
        else
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal([field], (await ReadValidationErrorsAsync(response)).Keys);
            await AssertNothingWrittenAsync(factory);
        }
    }

    // A whole number is required; JSON cannot carry 12.5 into an integer field.
    [Theory]
    [InlineData("12.5")]
    [InlineData("\"125.000\"")]
    public async Task Starting_mileage_that_is_not_a_whole_number_is_rejected_and_nothing_is_written(string mileage)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var json = $$"""{"plate":"BG 253-KL","make":"Iveco","model":"Daily","startingMileage":{{mileage}}}""";

        var response = await PostCreateAsync(client, new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertNothingWrittenAsync(factory);
    }

    [Fact]
    public async Task Make_and_model_are_whitespace_normalized_and_the_norm_is_stored_with_one_decimal()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var request = ValidRequest();
        request["make"] = "  Mercedes   Benz ";
        request["model"] = "\tSprinter  316 ";
        request["consumptionNorm"] = 32.50m;

        var response = await PostCreateAsync(client, request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.Equal("Mercedes Benz", stored.Make);
        Assert.Equal("Sprinter 316", stored.Model);
        using var body = await ReadJsonAsync(response);
        Assert.Equal("32.5", body.RootElement.GetProperty("consumptionNorm").GetRawText());
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        using var changes = JsonDocument.Parse(entry.Changes);
        Assert.Equal("32.5", changes.RootElement.GetProperty("ConsumptionNorm").GetProperty("New").GetRawText());
    }

    [Fact]
    public async Task Past_dates_are_accepted_and_absent_values_are_stored_as_null()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var past = await PostCreateAsync(client, new Dictionary<string, object?>
        {
            ["plate"] = "BG 253-KL",
            ["make"] = "Iveco",
            ["model"] = "Daily",
            ["startingMileage"] = 0,
            ["registrationExpiresOn"] = "2001-01-31",
            ["nextInspectionOn"] = "1999-12-31"
        });
        var absent = await PostCreateAsync(client, new Dictionary<string, object?>
        {
            ["plate"] = "NS 101-AB",
            ["make"] = "Iveco",
            ["model"] = "Daily",
            ["startingMileage"] = 0
        });

        Assert.Equal(HttpStatusCode.Created, past.StatusCode);
        using (var body = await ReadJsonAsync(past))
        {
            Assert.Equal("expired", body.RootElement.GetProperty("registrationExpiryWarning").GetString());
            Assert.Equal("expired", body.RootElement.GetProperty("nextInspectionWarning").GetString());
        }

        Assert.Equal(HttpStatusCode.Created, absent.StatusCode);
        var vehicles = await VehiclesAsync(factory);
        var withDates = vehicles.Single(vehicle => vehicle.RegistrationPlate == "BG 253-KL");
        Assert.Equal(new DateOnly(2001, 1, 31), withDates.RegistrationExpiresOn);
        Assert.Equal(new DateOnly(1999, 12, 31), withDates.NextInspectionOn);
        Assert.Null(withDates.ConsumptionNorm);
        var withoutDates = vehicles.Single(vehicle => vehicle.RegistrationPlate == "NS 101-AB");
        Assert.Null(withoutDates.RegistrationExpiresOn);
        Assert.Null(withoutDates.NextInspectionOn);
        Assert.Null(withoutDates.ConsumptionNorm);
    }

    [Fact]
    public async Task Successful_create_adds_exactly_one_vehicle_created_audit_entry_for_the_acting_user()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var actor = await FindUserAsync(factory, Username);
        var request = ValidRequest();
        request["plate"] = "bg 253-kl";

        var response = await PostCreateAsync(client, request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var vehicle = Assert.Single(await VehiclesAsync(factory));
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal(AuditActorTypes.SignedInUser, entry.ActorType);
        Assert.Equal(actor.Id, entry.ActorUserId);
        Assert.Equal(Username, entry.ActorName);
        Assert.Equal("VehicleCreated", entry.Operation);
        Assert.Equal("Vehicle", entry.EntityType);
        Assert.Equal(vehicle.Id.ToString(CultureInfo.InvariantCulture), entry.EntityId);
        Assert.Equal("BG 253-KL", entry.EntityKey);
        Assert.Equal(DateTime.UtcNow, entry.OccurredAtUtc, TimeSpan.FromMinutes(1));

        using var changes = JsonDocument.Parse(entry.Changes);
        var root = changes.RootElement;
        Assert.Equal(
            [
                "RegistrationPlate", "Make", "Model", "StartingMileage", "RegistrationExpiresOn", "NextInspectionOn",
                "ConsumptionNorm", "Status", "CurrentDriver", "IsActive"
            ],
            root.EnumerateObject().Select(property => property.Name));
        foreach (var change in root.EnumerateObject())
        {
            Assert.Equal(["Old", "New"], change.Value.EnumerateObject().Select(property => property.Name));
            Assert.Equal(JsonValueKind.Null, change.Value.GetProperty("Old").ValueKind);
        }

        Assert.Equal("\"BG 253-KL\"", New(root, "RegistrationPlate"));
        Assert.Equal("\"Iveco\"", New(root, "Make"));
        Assert.Equal("\"Daily\"", New(root, "Model"));
        Assert.Equal("125000", New(root, "StartingMileage"));
        Assert.Equal("\"2099-12-20\"", New(root, "RegistrationExpiresOn"));
        Assert.Equal("\"2099-06-01\"", New(root, "NextInspectionOn"));
        Assert.Equal("32.5", New(root, "ConsumptionNorm"));
        Assert.Equal("\"AVAILABLE\"", New(root, "Status"));
        Assert.Equal("null", New(root, "CurrentDriver"));
        Assert.Equal("true", New(root, "IsActive"));
    }

    [Fact]
    public async Task Absent_optional_values_are_recorded_as_null_in_the_audit_entry()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        var request = ValidRequest();
        request["registrationExpiresOn"] = null;
        request["nextInspectionOn"] = null;
        request["consumptionNorm"] = null;

        Assert.Equal(HttpStatusCode.Created, (await PostCreateAsync(client, request)).StatusCode);

        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        using var changes = JsonDocument.Parse(entry.Changes);
        Assert.Equal("null", New(changes.RootElement, "RegistrationExpiresOn"));
        Assert.Equal("null", New(changes.RootElement, "NextInspectionOn"));
        Assert.Equal("null", New(changes.RootElement, "ConsumptionNorm"));
    }

    // The trigger fails the audit insert only once the vehicle row already exists in the same
    // transaction, so the test proves that an earlier, successful write is undone.
    [Fact]
    public async Task Failed_audit_write_after_the_vehicle_insert_saves_no_vehicle()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        await InstallAuditFailureAfterVehicleInsertAsync(factory.DatabasePath);

        var response = await PostCreateAsync(client, ValidRequest());

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        await AssertApiErrorAsync(response, "UNEXPECTED_ERROR", "Došlo je do neočekivane greške na serveru.");
        Assert.True(AuditFailureWasLogged(factory.LoggerProvider), "The injected audit failure did not fire.");
        await AssertNothingWrittenAsync(factory);
    }

    [Fact]
    public async Task Exhausted_busy_retries_return_503_database_busy_and_commit_nothing()
    {
        await using var factory = await CreateFactoryAsync(busyTimeoutSeconds: 1);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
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
            entry => entry.Contains("VehicleCreateTransaction exhausted its retry budget after 3 attempts", StringComparison.Ordinal));
        await AssertNothingWrittenAsync(factory);
    }

    // The driver list shows the new plate once it is read again (docs/DESIGN.md, driver list `Vozilo`).
    [Theory]
    [InlineData(UserRoles.Operator)]
    [InlineData(UserRoles.Administrator)]
    public async Task Create_with_a_free_driver_returns_201_with_that_driver_and_the_driver_list_shows_the_plate(string role)
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        await SeedDriverAsync(factory, "Ana", "Ilić");
        using var client = await SignInNewUserAsync(factory, role);
        var request = ValidRequest();
        request["driverId"] = marko.Id;

        var response = await PostCreateAsync(client, request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        AssertCurrentDriver(body.RootElement, marko.Id, "Marko", "Petrović");
        Assert.Equal("AVAILABLE", body.RootElement.GetProperty("status").GetString());
        Assert.Equal(1, body.RootElement.GetProperty("version").GetInt32());
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.Equal(marko.Id, stored.CurrentDriverId);

        using var read = await ReadJsonAsync(await client.GetAsync($"/api/vehicles/{stored.Id}"));
        AssertCurrentDriver(read.RootElement, marko.Id, "Marko", "Petrović");
        using var drivers = await ReadJsonAsync(await client.GetAsync("/api/drivers"));
        var items = drivers.RootElement.GetProperty("items").EnumerateArray().ToList();
        var markoRow = items.Single(item => item.GetProperty("id").GetInt32() == marko.Id);
        Assert.Equal("BG 253-KL", markoRow.GetProperty("currentVehicle").GetProperty("plate").GetString());
        var anaRow = items.Single(item => item.GetProperty("id").GetInt32() != marko.Id);
        Assert.Equal(JsonValueKind.Null, anaRow.GetProperty("currentVehicle").ValueKind);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("absent")]
    public async Task Create_without_a_driver_returns_201_without_a_driver(string driverId)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedDriverAsync(factory, "Marko", "Petrović");
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var request = ValidRequest();
        if (driverId == "null")
        {
            request["driverId"] = null;
        }

        var response = await PostCreateAsync(client, request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("currentDriver").ValueKind);
        Assert.Null(Assert.Single(await VehiclesAsync(factory)).CurrentDriverId);
    }

    // The driver is never moved automatically: the other vehicle keeps the driver.
    [Fact]
    public async Task Driver_on_another_vehicle_returns_driver_already_assigned_naming_its_plate_and_creates_nothing()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var other = await SeedVehicleAsync(factory, "BG 253-KL", currentDriverId: marko.Id);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var request = ValidRequest();
        request["plate"] = "NS 101-AB";
        request["driverId"] = marko.Id;

        var response = await PostCreateAsync(client, request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "DRIVER_ALREADY_ASSIGNED", "Vozač je već dodeljen vozilu BG 253-KL.");
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.Equal((other.Id, marko.Id), (stored.Id, stored.CurrentDriverId));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        // The ordinary check refuses it before any write, so no database error is logged.
        Assert.DoesNotContain(
            factory.LoggerProvider.Records,
            record => record.Level >= Microsoft.Extensions.Logging.LogLevel.Error
                && record.Category.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Unknown_driver_returns_404_driver_not_found_and_creates_nothing()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var request = ValidRequest();
        request["driverId"] = marko.Id + 1000;

        var response = await PostCreateAsync(client, request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "DRIVER_NOT_FOUND", "Vozač nije pronađen.");
        await AssertNothingWrittenAsync(factory);
    }

    // docs/DESIGN.md, "Vehicle creation check order": the taken plate comes before the driver on
    // another vehicle, and an unknown driver (404) comes before both.
    [Fact]
    public async Task Taken_plate_with_a_driver_on_another_vehicle_returns_plate_taken()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        await SeedVehicleAsync(factory, "BG 253-KL");
        await SeedVehicleAsync(factory, "NS 101-AB", currentDriverId: marko.Id);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var request = ValidRequest();
        request["driverId"] = marko.Id;

        var response = await PostCreateAsync(client, request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertApiErrorAsync(response, "VEHICLE_PLATE_TAKEN", "Vozilo sa registarskom oznakom BG 253-KL već postoji.");
        Assert.Equal(2, (await VehiclesAsync(factory)).Count);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Fact]
    public async Task Unknown_driver_with_a_taken_plate_returns_404_driver_not_found()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedVehicleAsync(factory, "BG 253-KL");
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var request = ValidRequest();
        request["driverId"] = 999;

        var response = await PostCreateAsync(client, request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        await AssertApiErrorAsync(response, "DRIVER_NOT_FOUND", "Vozač nije pronađen.");
        Assert.Single(await VehiclesAsync(factory));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    // Both requests pass the driver check, which runs before the transaction, before either
    // transaction begins: only the unique index on the current driver can stop the second insert.
    [Fact]
    public async Task Concurrent_creates_with_one_driver_produce_one_201_and_one_driver_already_assigned()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        using var firstClient = await SignInNewUserAsync(factory, UserRoles.Operator);
        await SeedUserAsync(factory, "drugi", [UserRoles.Administrator]);
        using var secondClient = factory.CreateHttpsClient();
        await SignInAsync(secondClient, "drugi");
        var firstToken = await GetTokenAsync(firstClient);
        var secondToken = await GetTokenAsync(secondClient);
        var firstRequest = ValidRequest();
        firstRequest["driverId"] = marko.Id;
        var secondRequest = ValidRequest();
        secondRequest["plate"] = "NS 101-AB";
        secondRequest["driverId"] = marko.Id;

        factory.TransactionBarrier.Arm(participantCount: 2);
        var responses = await Task.WhenAll(
            PostCreateAsync(firstClient, firstRequest, firstToken),
            PostCreateAsync(secondClient, secondRequest, secondToken));

        Assert.True(factory.TransactionBarrier.Released);
        Assert.Equal(
            [HttpStatusCode.Created, HttpStatusCode.BadRequest],
            responses.Select(response => response.StatusCode).Order());
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.Equal(marko.Id, stored.CurrentDriverId);
        await AssertApiErrorAsync(
            responses.Single(response => response.StatusCode == HttpStatusCode.BadRequest),
            "DRIVER_ALREADY_ASSIGNED",
            $"Vozač je već dodeljen vozilu {stored.RegistrationPlate}.");
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.DoesNotContain(
            factory.LoggerProvider.Records,
            record => record.Level >= Microsoft.Extensions.Logging.LogLevel.Error
                && record.Category.EndsWith("ApiExceptionHandler", StringComparison.Ordinal));
    }

    // The same plate and the same driver race: SQLite reports one of the two indexes, and the
    // loser still gets the plate error first, as the ordinary checks would give it.
    [Fact]
    public async Task Concurrent_creates_with_one_plate_and_one_driver_give_the_loser_plate_taken()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        using var firstClient = await SignInNewUserAsync(factory, UserRoles.Operator);
        await SeedUserAsync(factory, "drugi", [UserRoles.Administrator]);
        using var secondClient = factory.CreateHttpsClient();
        await SignInAsync(secondClient, "drugi");
        var firstToken = await GetTokenAsync(firstClient);
        var secondToken = await GetTokenAsync(secondClient);
        var request = ValidRequest();
        request["driverId"] = marko.Id;

        factory.TransactionBarrier.Arm(participantCount: 2);
        var responses = await Task.WhenAll(
            PostCreateAsync(firstClient, request, firstToken),
            PostCreateAsync(secondClient, request, secondToken));

        Assert.True(factory.TransactionBarrier.Released);
        Assert.Equal(
            [HttpStatusCode.Created, HttpStatusCode.BadRequest],
            responses.Select(response => response.StatusCode).Order());
        await AssertApiErrorAsync(
            responses.Single(response => response.StatusCode == HttpStatusCode.BadRequest),
            "VEHICLE_PLATE_TAKEN",
            "Vozilo sa registarskom oznakom BG 253-KL već postoji.");
        Assert.Equal(marko.Id, Assert.Single(await VehiclesAsync(factory)).CurrentDriverId);
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    // The name as it was when the vehicle was created: a later rename does not change the entry.
    [Fact]
    public async Task Audit_entry_records_the_chosen_driver_reference()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var request = ValidRequest();
        request["driverId"] = marko.Id;

        Assert.Equal(HttpStatusCode.Created, (await PostCreateAsync(client, request)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var driver = await dbContext.Drivers.SingleAsync(candidate => candidate.Id == marko.Id);
            driver.LastName = "Marković";
            await dbContext.SaveChangesAsync();
        }

        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal("VehicleCreated", entry.Operation);
        using var changes = JsonDocument.Parse(entry.Changes);
        var currentDriver = changes.RootElement.GetProperty("CurrentDriver");
        Assert.Equal(JsonValueKind.Null, currentDriver.GetProperty("Old").ValueKind);
        var reference = currentDriver.GetProperty("New");
        Assert.Equal(["Id", "Name"], reference.EnumerateObject().Select(property => property.Name));
        Assert.Equal(marko.Id, reference.GetProperty("Id").GetInt32());
        Assert.Equal("Petrović Marko", reference.GetProperty("Name").GetString());
        Assert.Equal("\"AVAILABLE\"", New(changes.RootElement, "Status"));
    }

    private static Dictionary<string, object?> ValidRequest() => new()
    {
        ["plate"] = "BG 253-KL",
        ["make"] = "Iveco",
        ["model"] = "Daily",
        ["startingMileage"] = 125000,
        ["registrationExpiresOn"] = "2099-12-20",
        ["nextInspectionOn"] = "2099-06-01",
        ["consumptionNorm"] = 32.5m
    };

    private static string New(JsonElement root, string field) => root.GetProperty(field).GetProperty("New").GetRawText();

    private static async Task InstallAuditFailureAfterVehicleInsertAsync(string databasePath)
    {
        await using var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        await connection.OpenAsync();
        await ExecuteAsync(
            connection,
            "CREATE TRIGGER FailAuditAfterVehicleInsert BEFORE INSERT ON AuditEntries "
            + "WHEN NEW.EntityType = 'Vehicle' AND EXISTS (SELECT 1 FROM Vehicles WHERE CAST(Id AS TEXT) = NEW.EntityId) "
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

    private static async Task AssertNothingWrittenAsync(AuthenticationWebApplicationFactory factory)
    {
        Assert.Empty(await VehiclesAsync(factory));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    private static async Task<List<Vehicle>> VehiclesAsync(AuthenticationWebApplicationFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .Vehicles.AsNoTracking().Include(vehicle => vehicle.Status).ToListAsync();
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
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/vehicles") { Content = content };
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

    // The production seed supplies the vehicle statuses that a new vehicle refers to.
    private static async Task<AuthenticationWebApplicationFactory> CreateFactoryAsync(int busyTimeoutSeconds = 5)
    {
        var factory = new AuthenticationWebApplicationFactory(busyTimeoutSeconds: busyTimeoutSeconds);
        await factory.InitializeDatabaseAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.SeedProductionDataAsync();
        return factory;
    }

    // Written directly, so the driver checks are tested without the driver endpoints.
    private static async Task<Driver> SeedDriverAsync(AuthenticationWebApplicationFactory factory, string firstName, string lastName)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var driver = new Driver { FirstName = firstName, LastName = lastName };
        dbContext.Drivers.Add(driver);
        await dbContext.SaveChangesAsync();
        return driver;
    }

    private static void AssertCurrentDriver(JsonElement vehicle, int id, string firstName, string lastName)
    {
        var driver = vehicle.GetProperty("currentDriver");
        Assert.Equal(["id", "firstName", "lastName"], driver.EnumerateObject().Select(property => property.Name));
        Assert.Equal(id, driver.GetProperty("id").GetInt32());
        Assert.Equal(firstName, driver.GetProperty("firstName").GetString());
        Assert.Equal(lastName, driver.GetProperty("lastName").GetString());
    }

    // Written directly, so the read endpoint is tested without the create endpoint.
    private static async Task<Vehicle> SeedVehicleAsync(
        AuthenticationWebApplicationFactory factory,
        string plate,
        int? currentDriverId = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var status = await dbContext.VehicleStatuses.SingleAsync(candidate => candidate.Code == VehicleStatusCodes.Available);
        var vehicle = new Vehicle
        {
            RegistrationPlate = plate,
            Make = "Marka",
            Model = "Model",
            StartingMileage = 1000,
            Status = status,
            CurrentDriverId = currentDriverId
        };
        dbContext.Vehicles.Add(vehicle);
        await dbContext.SaveChangesAsync();
        return vehicle;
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
