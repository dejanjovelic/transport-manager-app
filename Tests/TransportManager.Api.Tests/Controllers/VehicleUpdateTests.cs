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
using TransportManager.Api.Startup;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Controllers;

public sealed class VehicleUpdateTests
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
    private const string VersionMessage = "Verzija vozila je obavezna.";
    private const string ConflictMessage = "Vozilo je u međuvremenu izmenjeno. Učitajte ponovo i ponovite izmenu.";

    private const string AuditFailureMessage = "Injected audit write failure after the vehicle update.";

    // Every stored field starts different from what ChangedRequest writes, so a missed or wrong
    // write is visible. The dates are far ahead, so their warnings are "none".
    private const string StoredPlate = "BG 253-KL";
    private const string StoredMake = "Iveco";
    private const string StoredModel = "Daily";
    private const int StoredStartingMileage = 125000;
    private static readonly DateOnly StoredRegistrationExpiresOn = new(2099, 12, 20);
    private static readonly DateOnly StoredNextInspectionOn = new(2099, 6, 1);
    private const decimal StoredConsumptionNorm = 32.5m;

    [Theory]
    [InlineData(UserRoles.Operator)]
    [InlineData(UserRoles.Administrator)]
    public async Task Operator_and_administrator_change_every_field_and_get_200_with_the_new_values_and_version(string role)
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, version: 4);
        using var client = await SignInNewUserAsync(factory, role);

        var response = await PutUpdateAsync(client, vehicle.Id, ChangedRequest(version: 4));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        using var body = await ReadJsonAsync(response);
        var updated = body.RootElement;
        Assert.Equal(vehicle.Id, updated.GetProperty("id").GetInt32());
        Assert.Equal("NS 100-AA", updated.GetProperty("plate").GetString());
        Assert.Equal("Mercedes", updated.GetProperty("make").GetString());
        Assert.Equal("Sprinter", updated.GetProperty("model").GetString());
        Assert.Equal(130000, updated.GetProperty("startingMileage").GetInt32());
        Assert.Equal("2099-11-30", updated.GetProperty("registrationExpiresOn").GetString());
        Assert.Equal("2099-05-15", updated.GetProperty("nextInspectionOn").GetString());
        Assert.Equal(28.4m, updated.GetProperty("consumptionNorm").GetDecimal());
        Assert.Equal(5, updated.GetProperty("version").GetInt32());

        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.Equal("NS 100-AA", stored.RegistrationPlate);
        Assert.Equal("Mercedes", stored.Make);
        Assert.Equal("Sprinter", stored.Model);
        Assert.Equal(130000, stored.StartingMileage);
        Assert.Equal(new DateOnly(2099, 11, 30), stored.RegistrationExpiresOn);
        Assert.Equal(new DateOnly(2099, 5, 15), stored.NextInspectionOn);
        Assert.Equal(28.4m, stored.ConsumptionNorm);
        Assert.Equal(5, stored.Version);

        var read = await client.GetAsync($"/api/vehicles/{vehicle.Id}");
        Assert.Equal(updated.GetRawText(), (await ReadJsonAsync(read)).RootElement.GetRawText());
    }

    [Fact]
    public async Task Viewer_gets_an_empty_403_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        var response = await PutUpdateAsync(client, vehicle.Id, ChangedRequest(version: 1));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        AssertNoStore(response);
        await AssertNothingChangedAsync(factory);
    }

    [Fact]
    public async Task Restricted_session_gets_an_empty_403_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory);
        await SeedUserAsync(factory, "privremeni", [UserRoles.Administrator], mustChangePassword: true);
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, "privremeni");

        var response = await PutUpdateAsync(client, vehicle.Id, ChangedRequest(version: 1));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        await AssertNothingChangedAsync(factory);
    }

    [Fact]
    public async Task Anonymous_request_gets_an_empty_401_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory);
        using var client = factory.CreateHttpsClient();

        var response = await PutUpdateAsync(client, vehicle.Id, ChangedRequest(version: 1));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        await AssertNothingChangedAsync(factory);
    }

    [Fact]
    public async Task Missing_or_invalid_antiforgery_token_returns_400_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var missing = await PutUpdateAsync(client, vehicle.Id, ChangedRequest(version: 1), includeToken: false);
        var invalid = await PutUpdateAsync(client, vehicle.Id, ChangedRequest(version: 1), token: "invalid");

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await AssertNothingChangedAsync(factory);
    }

    [Fact]
    public async Task Unknown_identifier_returns_vehicle_not_found_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedVehicleAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutUpdateAsync(client, 999, ChangedRequest(version: 1));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "VEHICLE_NOT_FOUND", "Vozilo nije pronađeno.");
        await AssertNothingChangedAsync(factory);
    }

    // Both an older and a newer version than the stored one are stale: only equality is current.
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task Stale_version_returns_409_vehicle_version_conflict_and_nothing_changes(int sentVersion)
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, version: 3);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutUpdateAsync(client, vehicle.Id, ChangedRequest(sentVersion));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "VEHICLE_VERSION_CONFLICT", ConflictMessage);
        await AssertNothingChangedAsync(factory, expectedVersion: 3);
    }

    // Two forms opened at version 1: the first save wins, and the second, which still sends 1,
    // is refused instead of overwriting the first.
    [Fact]
    public async Task Second_save_from_a_form_loaded_before_the_first_save_returns_409()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var first = await PutUpdateAsync(client, vehicle.Id, ChangedRequest(version: 1));
        var secondRequest = ChangedRequest(version: 1);
        secondRequest["model"] = "Vito";
        var second = await PutUpdateAsync(client, vehicle.Id, secondRequest);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        await AssertApiErrorAsync(second, "VEHICLE_VERSION_CONFLICT", ConflictMessage);
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.Equal("Sprinter", stored.Model);
        Assert.Equal(2, stored.Version);
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    // The version is checked before the plate: a stale save of a taken plate is a conflict.
    [Fact]
    public async Task Stale_version_is_reported_before_a_taken_plate()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, version: 2);
        await SeedVehicleAsync(factory, plate: "NS 100-AA");
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutUpdateAsync(client, vehicle.Id, ChangedRequest(version: 1));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertApiErrorAsync(response, "VEHICLE_VERSION_CONFLICT", ConflictMessage);
    }

    [Fact]
    public async Task Stale_unchanged_save_returns_409_not_a_no_op()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, version: 2);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutUpdateAsync(client, vehicle.Id, UnchangedRequest(version: 1));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertApiErrorAsync(response, "VEHICLE_VERSION_CONFLICT", ConflictMessage);
        await AssertNothingChangedAsync(factory, expectedVersion: 2);
    }

    [Fact]
    public async Task Unchanged_save_with_a_current_version_returns_200_without_a_write_or_an_audit_entry()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, version: 3);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutUpdateAsync(client, vehicle.Id, UnchangedRequest(version: 3));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(3, body.RootElement.GetProperty("version").GetInt32());
        Assert.Equal(StoredPlate, body.RootElement.GetProperty("plate").GetString());
        Assert.Equal(StoredMake, body.RootElement.GetProperty("make").GetString());
        await AssertNothingChangedAsync(factory, expectedVersion: 3);
    }

    // The comparison uses the normalized values, as they would be stored, never the raw request:
    // whitespace in the texts, the plate's letter case, and 32.50 against 32.5.
    [Fact]
    public async Task Save_that_differs_only_before_normalization_is_unchanged()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, version: 3);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var request = UnchangedRequest(version: 3);
        request["plate"] = "  bg   253-kl ";
        request["make"] = "\tIveco  ";
        request["model"] = " Daily ";
        request["consumptionNorm"] = 32.50m;

        var response = await PutUpdateAsync(client, vehicle.Id, request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(3, body.RootElement.GetProperty("version").GetInt32());
        await AssertNothingChangedAsync(factory, expectedVersion: 3);
    }

    // Make and model are only whitespace normalized and keep their letter case, unlike the plate.
    [Fact]
    public async Task Make_that_differs_only_in_letter_case_is_a_change_that_is_saved_and_audited()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, make: "iveco");
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var request = UnchangedRequest(version: 1);
        request["make"] = "Iveco";

        var response = await PutUpdateAsync(client, vehicle.Id, request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal("Iveco", body.RootElement.GetProperty("make").GetString());
        Assert.Equal(2, body.RootElement.GetProperty("version").GetInt32());
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.Equal("Iveco", stored.Make);
        Assert.Equal(2, stored.Version);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        using var changes = JsonDocument.Parse(entry.Changes);
        Assert.Equal(["Make"], changes.RootElement.EnumerateObject().Select(property => property.Name));
        AssertChange(changes.RootElement, "Make", "\"iveco\"", "\"Iveco\"");
    }

    [Fact]
    public async Task A_change_adds_exactly_one_audit_entry_with_only_the_changed_field()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var actor = await FindUserAsync(factory, Username);
        var request = UnchangedRequest(version: 1);
        request["startingMileage"] = 130000;

        Assert.Equal(HttpStatusCode.OK, (await PutUpdateAsync(client, vehicle.Id, request)).StatusCode);

        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal(AuditActorTypes.SignedInUser, entry.ActorType);
        Assert.Equal(actor.Id, entry.ActorUserId);
        Assert.Equal(Username, entry.ActorName);
        Assert.Equal("VehicleUpdated", entry.Operation);
        Assert.Equal("Vehicle", entry.EntityType);
        Assert.Equal(vehicle.Id.ToString(CultureInfo.InvariantCulture), entry.EntityId);
        Assert.Equal(StoredPlate, entry.EntityKey);
        Assert.Equal(DateTime.UtcNow, entry.OccurredAtUtc, TimeSpan.FromMinutes(1));

        using var changes = JsonDocument.Parse(entry.Changes);
        Assert.Equal(["StartingMileage"], changes.RootElement.EnumerateObject().Select(property => property.Name));
        AssertChange(changes.RootElement, "StartingMileage", "125000", "130000");
        Assert.Equal(2, Assert.Single(await VehiclesAsync(factory)).Version);
    }

    // Property names of the entity, dates as yyyy-MM-dd, the norm as a number; after a plate
    // change EntityKey is the new plate and the old plate stays in Changes.
    [Fact]
    public async Task Every_changed_field_is_audited_in_its_stable_form_and_the_entity_key_is_the_new_plate()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        Assert.Equal(HttpStatusCode.OK, (await PutUpdateAsync(client, vehicle.Id, ChangedRequest(version: 1))).StatusCode);

        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal("NS 100-AA", entry.EntityKey);
        using var changes = JsonDocument.Parse(entry.Changes);
        Assert.Equal(
            [
                "RegistrationPlate", "Make", "Model", "StartingMileage", "RegistrationExpiresOn",
                "NextInspectionOn", "ConsumptionNorm"
            ],
            changes.RootElement.EnumerateObject().Select(property => property.Name));
        AssertChange(changes.RootElement, "RegistrationPlate", "\"BG 253-KL\"", "\"NS 100-AA\"");
        AssertChange(changes.RootElement, "Make", "\"Iveco\"", "\"Mercedes\"");
        AssertChange(changes.RootElement, "Model", "\"Daily\"", "\"Sprinter\"");
        AssertChange(changes.RootElement, "StartingMileage", "125000", "130000");
        AssertChange(changes.RootElement, "RegistrationExpiresOn", "\"2099-12-20\"", "\"2099-11-30\"");
        AssertChange(changes.RootElement, "NextInspectionOn", "\"2099-06-01\"", "\"2099-05-15\"");
        AssertChange(changes.RootElement, "ConsumptionNorm", "32.5", "28.4");
    }

    [Fact]
    public async Task Clearing_the_dates_and_the_norm_stores_null_and_records_null_as_the_new_value()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var request = UnchangedRequest(version: 1);
        request["registrationExpiresOn"] = null;
        request["nextInspectionOn"] = null;
        request["consumptionNorm"] = null;

        Assert.Equal(HttpStatusCode.OK, (await PutUpdateAsync(client, vehicle.Id, request)).StatusCode);

        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.Null(stored.RegistrationExpiresOn);
        Assert.Null(stored.NextInspectionOn);
        Assert.Null(stored.ConsumptionNorm);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        using var changes = JsonDocument.Parse(entry.Changes);
        AssertChange(changes.RootElement, "RegistrationExpiresOn", "\"2099-12-20\"", "null");
        AssertChange(changes.RootElement, "NextInspectionOn", "\"2099-06-01\"", "null");
        AssertChange(changes.RootElement, "ConsumptionNorm", "32.5", "null");
    }

    [Fact]
    public async Task Changing_the_starting_mileage_changes_the_estimated_mileage()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var request = UnchangedRequest(version: 1);
        request["startingMileage"] = 98765;

        var response = await PutUpdateAsync(client, vehicle.Id, request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(98765, body.RootElement.GetProperty("startingMileage").GetInt32());
        Assert.Equal(98765, body.RootElement.GetProperty("estimatedMileage").GetInt32());
    }

    // The service judges against the system clock's local date: 15 days ahead is within the
    // 30-day window, and yesterday has passed.
    [Fact]
    public async Task Changing_a_date_updates_its_warning()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var today = DateOnly.FromDateTime(DateTime.Now);
        var request = UnchangedRequest(version: 1);
        request["registrationExpiresOn"] = today.AddDays(15).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        request["nextInspectionOn"] = today.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var response = await PutUpdateAsync(client, vehicle.Id, request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal("expiringSoon", body.RootElement.GetProperty("registrationExpiryWarning").GetString());
        Assert.Equal("expired", body.RootElement.GetProperty("nextInspectionWarning").GetString());
    }

    // The plate is compared without case, spaces, and hyphens; the error names the other
    // vehicle's stored plate. An inactive vehicle's plate is taken too.
    [Theory]
    [InlineData("NS 100-AA", true)]
    [InlineData("ns100aa", true)]
    [InlineData("NS-100 AA", false)]
    public async Task Plate_of_another_vehicle_is_taken_and_nothing_changes(string plate, bool otherIsActive)
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory);
        await SeedVehicleAsync(factory, plate: "NS 100-AA", isActive: otherIsActive);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var request = UnchangedRequest(version: 1);
        request["plate"] = plate;

        var response = await PutUpdateAsync(client, vehicle.Id, request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertApiErrorAsync(response, "VEHICLE_PLATE_TAKEN", "Vozilo sa registarskom oznakom NS 100-AA već postoji.");
        var stored = (await VehiclesAsync(factory)).Single(candidate => candidate.Id == vehicle.Id);
        Assert.Equal(StoredPlate, stored.RegistrationPlate);
        Assert.Equal(1, stored.Version);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    // The vehicle's own plate in another format is accepted and stored in its normalized form;
    // the new spelling is a change of the stored plate.
    [Fact]
    public async Task Own_plate_in_another_format_is_accepted()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var request = UnchangedRequest(version: 1);
        request["plate"] = "bg253kl";

        var response = await PutUpdateAsync(client, vehicle.Id, request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal("BG253KL", body.RootElement.GetProperty("plate").GetString());
        Assert.Equal(2, body.RootElement.GetProperty("version").GetInt32());
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal("BG253KL", entry.EntityKey);
    }

    [Fact]
    public async Task Edit_keeps_the_status_and_the_active_state()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, statusCode: VehicleStatusCodes.InService);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutUpdateAsync(client, vehicle.Id, ChangedRequest(version: 1));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(VehicleStatusCodes.InService, body.RootElement.GetProperty("status").GetString());
        Assert.True(body.RootElement.GetProperty("isActive").GetBoolean());
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.Equal(VehicleStatusCodes.InService, stored.Status.Code);
        Assert.True(stored.IsActive);
    }

    [Fact]
    public async Task Every_invalid_field_is_reported_at_once_under_its_camel_case_key_with_its_serbian_message()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutUpdateAsync(client, vehicle.Id, new Dictionary<string, object?>
        {
            ["plate"] = "B",
            ["make"] = "   ",
            ["model"] = new string('M', 51),
            ["startingMileage"] = -1,
            ["consumptionNorm"] = 0
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        var errors = await ReadValidationErrorsAsync(response);
        Assert.Equal(["consumptionNorm", "make", "model", "plate", "startingMileage", "version"], errors.Keys);
        Assert.Equal([PlateMessage], errors["plate"]);
        Assert.Equal([MakeMessage], errors["make"]);
        Assert.Equal([ModelMessage], errors["model"]);
        Assert.Equal([StartingMileageMessage], errors["startingMileage"]);
        Assert.Equal([ConsumptionNormMessage], errors["consumptionNorm"]);
        Assert.Equal([VersionMessage], errors["version"]);
        await AssertNothingChangedAsync(factory);
    }

    // The request format is checked first: a missing version is a field error even when the
    // vehicle does not exist or the request would otherwise be stale.
    [Theory]
    [InlineData("""{"plate":"NS 100-AA","make":"Mercedes","model":"Sprinter","startingMileage":1}""", false)]
    [InlineData("""{"plate":"NS 100-AA","make":"Mercedes","model":"Sprinter","startingMileage":1,"version":null}""", false)]
    [InlineData("""{"plate":"NS 100-AA","make":"Mercedes","model":"Sprinter","startingMileage":1}""", true)]
    public async Task Missing_version_is_a_field_error_not_a_conflict(string json, bool unknownVehicle)
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, version: 2);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutUpdateAsync(
            client,
            unknownVehicle ? 999 : vehicle.Id,
            new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = await ReadValidationErrorsAsync(response);
        Assert.Equal(["version"], errors.Keys);
        Assert.Equal([VersionMessage], errors["version"]);
        await AssertNothingChangedAsync(factory, expectedVersion: 2);
    }

    public static TheoryData<string, object?, bool> FieldBoundaries() => new()
    {
        { "plate", "B1", true },
        { "plate", "B", false },
        { "plate", "BG 123456789-KL", true },
        { "plate", "BG 1234567890-KL", false },
        { "make", new string('M', 50), true },
        { "make", new string('M', 51), false },
        { "model", new string('M', 50), true },
        { "model", new string('M', 51), false },
        { "startingMileage", 0, true },
        { "startingMileage", 9_999_999, true },
        { "startingMileage", 10_000_000, false },
        { "consumptionNorm", 0.1m, true },
        { "consumptionNorm", 100m, true },
        { "consumptionNorm", 100.1m, false },
        { "consumptionNorm", 32.55m, false }
    };

    [Theory]
    [MemberData(nameof(FieldBoundaries))]
    public async Task Field_limits_hold_at_their_exact_boundaries(string field, object? value, bool accepted)
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var request = UnchangedRequest(version: 1);
        request[field] = value;

        var response = await PutUpdateAsync(client, vehicle.Id, request);

        if (accepted)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(2, Assert.Single(await VehiclesAsync(factory)).Version);
        }
        else
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal([field], (await ReadValidationErrorsAsync(response)).Keys);
            await AssertNothingChangedAsync(factory);
        }
    }

    // The trigger fails the audit insert only once the vehicle row already holds the new version
    // in the same transaction, so the test proves that the earlier vehicle write is undone.
    [Fact]
    public async Task Failed_audit_write_after_the_vehicle_update_leaves_the_vehicle_unchanged()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        await InstallAuditFailureAfterVehicleUpdateAsync(factory.DatabasePath);

        var response = await PutUpdateAsync(client, vehicle.Id, ChangedRequest(version: 1));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        await AssertApiErrorAsync(response, "UNEXPECTED_ERROR", "Došlo je do neočekivane greške na serveru.");
        Assert.True(AuditFailureWasLogged(factory.LoggerProvider), "The injected audit failure did not fire.");
        await AssertNothingChangedAsync(factory);
    }

    [Fact]
    public async Task Exhausted_busy_retries_return_503_database_busy_and_commit_nothing()
    {
        await using var factory = await CreateFactoryAsync(busyTimeoutSeconds: 1);
        var vehicle = await SeedVehicleAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var token = await GetTokenAsync(client);

        HttpResponseMessage response;
        await using (var writeLock = await AcquireWriteLockAsync(factory.DatabasePath))
        {
            response = await PutUpdateAsync(client, vehicle.Id, ChangedRequest(version: 1), token);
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
            entry => entry.Contains("VehicleUpdateTransaction exhausted its retry budget after 3 attempts", StringComparison.Ordinal));
        await AssertNothingChangedAsync(factory);
    }

    private static Dictionary<string, object?> ChangedRequest(int version) => new()
    {
        ["plate"] = "ns 100-aa",
        ["make"] = "Mercedes",
        ["model"] = "Sprinter",
        ["startingMileage"] = 130000,
        ["registrationExpiresOn"] = "2099-11-30",
        ["nextInspectionOn"] = "2099-05-15",
        ["consumptionNorm"] = 28.4m,
        ["version"] = version
    };

    private static Dictionary<string, object?> UnchangedRequest(int version) => new()
    {
        ["plate"] = StoredPlate,
        ["make"] = StoredMake,
        ["model"] = StoredModel,
        ["startingMileage"] = StoredStartingMileage,
        ["registrationExpiresOn"] = "2099-12-20",
        ["nextInspectionOn"] = "2099-06-01",
        ["consumptionNorm"] = StoredConsumptionNorm,
        ["version"] = version
    };

    /// <summary>Compares the raw JSON of the change's old and new values.</summary>
    private static void AssertChange(JsonElement root, string field, string expectedOld, string expectedNew)
    {
        var change = root.GetProperty(field);
        Assert.Equal(expectedOld, change.GetProperty("Old").GetRawText());
        Assert.Equal(expectedNew, change.GetProperty("New").GetRawText());
    }

    private static async Task InstallAuditFailureAfterVehicleUpdateAsync(string databasePath)
    {
        await using var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        await connection.OpenAsync();
        await ExecuteAsync(
            connection,
            "CREATE TRIGGER FailAuditAfterVehicleUpdate BEFORE INSERT ON AuditEntries "
            + "WHEN NEW.EntityType = 'Vehicle' AND EXISTS (SELECT 1 FROM Vehicles "
            + "WHERE CAST(Id AS TEXT) = NEW.EntityId AND Version = 2 AND Model = 'Sprinter') "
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

    /// <summary>The seeded vehicle still has every stored value and version, and nothing was audited.</summary>
    private static async Task AssertNothingChangedAsync(AuthenticationWebApplicationFactory factory, int expectedVersion = 1)
    {
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.Equal(StoredPlate, stored.RegistrationPlate);
        Assert.Equal(StoredMake, stored.Make);
        Assert.Equal(StoredModel, stored.Model);
        Assert.Equal(StoredStartingMileage, stored.StartingMileage);
        Assert.Equal(StoredRegistrationExpiresOn, stored.RegistrationExpiresOn);
        Assert.Equal(StoredNextInspectionOn, stored.NextInspectionOn);
        Assert.Equal(StoredConsumptionNorm, stored.ConsumptionNorm);
        Assert.Equal(VehicleStatusCodes.Available, stored.Status.Code);
        Assert.Equal(expectedVersion, stored.Version);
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
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/vehicles/{id}") { Content = content };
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
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.SeedProductionDataAsync();
        return factory;
    }

    // Written directly, so the edit is tested without the create endpoint.
    private static async Task<Vehicle> SeedVehicleAsync(
        AuthenticationWebApplicationFactory factory,
        string plate = StoredPlate,
        string make = StoredMake,
        int version = 1,
        bool isActive = true,
        string statusCode = VehicleStatusCodes.Available)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var status = await dbContext.VehicleStatuses.SingleAsync(candidate => candidate.Code == statusCode);
        var vehicle = new Vehicle
        {
            RegistrationPlate = plate,
            Make = make,
            Model = StoredModel,
            StartingMileage = StoredStartingMileage,
            RegistrationExpiresOn = StoredRegistrationExpiresOn,
            NextInspectionOn = StoredNextInspectionOn,
            ConsumptionNorm = StoredConsumptionNorm,
            Status = status,
            IsActive = isActive,
            Version = version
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
