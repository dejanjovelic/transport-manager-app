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

public sealed class VehicleDeactivationTests
{
    private const string Password = "Privremena1!";
    private const string Username = "korisnik";

    private const string ReasonMessage = "Razlog deaktivacije je obavezan i može imati najviše 500 karaktera.";
    private const string AlreadyInactiveMessage = "Vozilo je već neaktivno.";
    private const string InactiveMessage = "Neaktivno vozilo se ne može menjati. Da biste ga izmenili, ponovo ga aktivirajte.";
    private const string ConflictMessage = "Vozilo je u međuvremenu izmenjeno. Učitajte ponovo i ponovite izmenu.";

    private const string AuditFailureMessage = "Injected audit write failure after the vehicle deactivation.";

    private const string Plate = "BG 253-KL";
    private const string OtherPlate = "NS 101-AB";

    [Fact]
    public async Task Administrator_deactivates_a_vehicle_with_a_driver_and_gets_200_with_the_stored_deactivation()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        // A status other than the default and a version above 1, so a wrong write of either shows.
        var vehicle = await SeedVehicleAsync(
            factory, Plate, currentDriverId: marko.Id, version: 4, statusCode: VehicleStatusCodes.InService);
        await SeedUserAsync(factory, Username, [UserRoles.Administrator], "Petar", "Jović");
        var administrator = await FindUserAsync(factory, Username);
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, Username);

        // Spaces around and inside the reason are normalized as for every vehicle text field.
        var before = DateTime.UtcNow;
        var response = await PostDeactivateAsync(client, vehicle.Id, Request("  Prodato   15.11.2026. "));
        var after = DateTime.UtcNow;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        using var body = await ReadJsonAsync(response);
        var reply = body.RootElement;
        Assert.Equal(vehicle.Id, reply.GetProperty("id").GetInt32());
        Assert.False(reply.GetProperty("isActive").GetBoolean());
        var deactivation = reply.GetProperty("deactivation");
        Assert.Equal("Prodato 15.11.2026.", deactivation.GetProperty("reason").GetString());
        // A UTC instant in ISO 8601 form ending in Z, taken during the request.
        var deactivatedAtText = deactivation.GetProperty("deactivatedAt").GetString()!;
        Assert.EndsWith("Z", deactivatedAtText, StringComparison.Ordinal);
        var deactivatedAt = DateTime.Parse(deactivatedAtText, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);
        Assert.InRange(deactivatedAt, before, after);
        Assert.Equal("Petar Jović", deactivation.GetProperty("deactivatedByName").GetString());
        Assert.Equal(JsonValueKind.Null, reply.GetProperty("currentDriver").ValueKind);
        Assert.Equal(VehicleStatusCodes.InService, reply.GetProperty("status").GetString());
        Assert.Equal(5, reply.GetProperty("version").GetInt32());

        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.False(stored.IsActive);
        Assert.Equal("Prodato 15.11.2026.", stored.DeactivationReason);
        Assert.Equal(deactivatedAt, DateTime.SpecifyKind(stored.DeactivatedAtUtc!.Value, DateTimeKind.Utc));
        Assert.Equal(administrator.Id, stored.DeactivatedByUserId);
        Assert.Equal("Petar Jović", stored.DeactivatedByName);
        Assert.Null(stored.CurrentDriverId);
        Assert.Equal(VehicleStatusCodes.InService, stored.Status.Code);
        Assert.Equal(5, stored.Version);
        Assert.Equal(Plate, stored.RegistrationPlate);

        // The driver is only removed from the vehicle: still stored, still active, version unchanged.
        var driver = Assert.Single(await DriversAsync(factory));
        Assert.True(driver.IsActive);
        Assert.Equal(1, driver.Version);

        var read = await client.GetAsync($"/api/vehicles/{vehicle.Id}");
        Assert.Equal(reply.GetRawText(), (await ReadJsonAsync(read)).RootElement.GetRawText());
    }

    [Fact]
    public async Task Deactivating_a_vehicle_with_a_driver_adds_one_audit_entry_with_the_removed_driver()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var vehicle = await SeedVehicleAsync(factory, Plate, currentDriverId: marko.Id, version: 2);
        await SeedUserAsync(factory, Username, [UserRoles.Administrator], "Petar", "Jović");
        var administrator = await FindUserAsync(factory, Username);
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, Username);

        var response = await PostDeactivateAsync(client, vehicle.Id, Request("Prodato"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal(AuditOperations.VehicleDeactivated, entry.Operation);
        Assert.Equal(AuditEntityTypes.Vehicle, entry.EntityType);
        Assert.Equal(vehicle.Id.ToString(CultureInfo.InvariantCulture), entry.EntityId);
        Assert.Equal(Plate, entry.EntityKey);
        Assert.Equal(AuditActorTypes.SignedInUser, entry.ActorType);
        Assert.Equal(administrator.Id, entry.ActorUserId);
        // The audit names the username, while the vehicle stores the full name (docs/DESIGN.md).
        Assert.Equal(Username, entry.ActorName);
        Assert.Equal(Assert.Single(await VehiclesAsync(factory)).DeactivatedAtUtc, entry.OccurredAtUtc);
        // Compared after parsing: the stored JSON escapes ć as \u0107.
        using var changes = JsonDocument.Parse(entry.Changes);
        var root = changes.RootElement;
        Assert.Equal(["IsActive", "DeactivationReason", "CurrentDriver"], root.EnumerateObject().Select(property => property.Name));
        Assert.True(root.GetProperty("IsActive").GetProperty("Old").GetBoolean());
        Assert.False(root.GetProperty("IsActive").GetProperty("New").GetBoolean());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("DeactivationReason").GetProperty("Old").ValueKind);
        Assert.Equal("Prodato", root.GetProperty("DeactivationReason").GetProperty("New").GetString());
        var oldDriver = root.GetProperty("CurrentDriver").GetProperty("Old");
        Assert.Equal(marko.Id, oldDriver.GetProperty("Id").GetInt32());
        Assert.Equal("Petrović Marko", oldDriver.GetProperty("Name").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("CurrentDriver").GetProperty("New").ValueKind);
    }

    [Fact]
    public async Task Deactivating_a_vehicle_without_a_driver_records_no_current_driver_change()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, Plate);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        var response = await PostDeactivateAsync(client, vehicle.Id, Request("Prodato"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(2, body.RootElement.GetProperty("version").GetInt32());
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal(
            """{"IsActive":{"Old":true,"New":false},"DeactivationReason":{"Old":null,"New":"Prodato"}}""",
            entry.Changes);
    }

    [Theory]
    [InlineData(UserRoles.Operator)]
    [InlineData(UserRoles.Viewer)]
    public async Task Operator_and_viewer_get_an_empty_403_and_nothing_changes(string role)
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, Plate);
        using var client = await SignInNewUserAsync(factory, role);

        var response = await PostDeactivateAsync(client, vehicle.Id, Request("Prodato"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        AssertNoStore(response);
        await AssertNothingChangedAsync(factory);
    }

    [Fact]
    public async Task Restricted_session_gets_an_empty_403_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, Plate);
        await SeedUserAsync(factory, "privremeni", [UserRoles.Administrator], mustChangePassword: true);
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, "privremeni");

        var response = await PostDeactivateAsync(client, vehicle.Id, Request("Prodato"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        await AssertNothingChangedAsync(factory);
    }

    [Fact]
    public async Task Anonymous_request_gets_an_empty_401_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, Plate);
        using var client = factory.CreateHttpsClient();

        var response = await PostDeactivateAsync(client, vehicle.Id, Request("Prodato"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        await AssertNothingChangedAsync(factory);
    }

    [Fact]
    public async Task Missing_or_invalid_antiforgery_token_returns_400_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, Plate);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        var missing = await PostDeactivateAsync(client, vehicle.Id, Request("Prodato"), includeToken: false);
        var invalid = await PostDeactivateAsync(client, vehicle.Id, Request("Prodato"), token: "invalid");

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await AssertNothingChangedAsync(factory);
    }

    public static TheoryData<string> InvalidReasons => new()
    {
        """{"reason":""}""",
        """{"reason":"   "}""",
        """{"reason":null}""",
        "{}",
        // 501 characters, and 501 after the spaces around it are trimmed.
        $$"""{"reason":"{{new string('a', 501)}}"}""",
        $$"""{"reason":"  {{new string('a', 501)}}  "}""",
        // 501 after inner spaces are collapsed: 250 + 1 + 250.
        $$"""{"reason":"{{new string('a', 250)}}    {{new string('b', 250)}}"}""",
    };

    [Theory]
    [MemberData(nameof(InvalidReasons))]
    public async Task A_blank_missing_or_too_long_reason_is_a_field_error_and_nothing_changes(string json)
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, Plate);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        var response = await PostDeactivateAsync(client, vehicle.Id, Json(json));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = await ReadValidationErrorsAsync(response);
        Assert.Equal(["reason"], errors.Keys);
        Assert.Equal([ReasonMessage], errors["reason"]);
        await AssertNothingChangedAsync(factory);
    }

    // Exactly 500 characters is allowed, also when the spaces around and inside it would make the
    // raw value longer: the limit counts the normalized reason.
    [Theory]
    [InlineData(500, "", "")]
    [InlineData(500, "   ", "   ")]
    public async Task A_reason_of_500_characters_after_normalization_is_accepted(int length, string before, string after)
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, Plate);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        var reason = new string('a', 249) + "     " + new string('b', length - 250);

        var response = await PostDeactivateAsync(client, vehicle.Id, Request(before + reason + after));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.Equal(length, stored.DeactivationReason!.Length);
        Assert.Equal(new string('a', 249) + " " + new string('b', length - 250), stored.DeactivationReason);
    }

    [Fact]
    public async Task Unknown_identifier_returns_vehicle_not_found_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedVehicleAsync(factory, Plate);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        var response = await PostDeactivateAsync(client, 999, Request("Prodato"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "VEHICLE_NOT_FOUND", "Vozilo nije pronađeno.");
        await AssertNothingChangedAsync(factory);
    }

    [Fact]
    public async Task Inactive_vehicle_returns_vehicle_already_inactive_and_keeps_its_first_deactivation()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedInactiveVehicleAsync(factory, Plate, version: 3);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        var response = await PostDeactivateAsync(client, vehicle.Id, Request("Opet"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "VEHICLE_ALREADY_INACTIVE", AlreadyInactiveMessage);
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.False(stored.IsActive);
        Assert.Equal("Prodato", stored.DeactivationReason);
        Assert.Equal("Ana Anić", stored.DeactivatedByName);
        Assert.Equal(3, stored.Version);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    // Both requests reach the barrier before either transaction begins; the write lock then
    // serializes them, and the second reads the first one's deactivation.
    [Fact]
    public async Task Of_two_concurrent_deactivations_one_succeeds_and_the_other_gets_vehicle_already_inactive()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, Plate);
        using var firstClient = await SignInNewUserAsync(factory, UserRoles.Administrator);
        await SeedUserAsync(factory, "drugi", [UserRoles.Administrator], "Drugi", "Administrator");
        using var secondClient = factory.CreateHttpsClient();
        await SignInAsync(secondClient, "drugi");
        var firstToken = await GetTokenAsync(firstClient);
        var secondToken = await GetTokenAsync(secondClient);

        factory.TransactionBarrier.Arm(participantCount: 2);
        var responses = await Task.WhenAll(
            PostDeactivateAsync(firstClient, vehicle.Id, Request("Prvi razlog"), firstToken),
            PostDeactivateAsync(secondClient, vehicle.Id, Request("Drugi razlog"), secondToken));

        Assert.True(factory.TransactionBarrier.Released);
        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.BadRequest],
            responses.Select(response => response.StatusCode).Order());
        var winnerIndex = responses[0].StatusCode == HttpStatusCode.OK ? 0 : 1;
        await AssertApiErrorAsync(responses[1 - winnerIndex], "VEHICLE_ALREADY_INACTIVE", AlreadyInactiveMessage);
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.Equal(winnerIndex == 0 ? "Prvi razlog" : "Drugi razlog", stored.DeactivationReason);
        Assert.Equal(2, stored.Version);
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    // Deactivation uses no version: a status change made in the meantime does not block it.
    [Fact]
    public async Task A_change_made_in_the_meantime_does_not_block_the_deactivation()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, Plate);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        var statusChange = await SendAsync(
            client, HttpMethod.Put, $"/api/vehicles/{vehicle.Id}/status", new { status = VehicleStatusCodes.OnTrip, version = 1 });
        var response = await PostDeactivateAsync(client, vehicle.Id, Request("Prodato"));

        Assert.Equal(HttpStatusCode.OK, statusChange.StatusCode);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.False(stored.IsActive);
        Assert.Equal(VehicleStatusCodes.OnTrip, stored.Status.Code);
        Assert.Equal(3, stored.Version);
    }

    [Fact]
    public async Task The_removed_driver_shows_no_vehicle_in_the_driver_list_read_again()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var vehicle = await SeedVehicleAsync(factory, Plate, currentDriverId: marko.Id);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        var before = await DriverListRowAsync(client, marko.Id);
        Assert.Equal(Plate, before.GetProperty("currentVehicle").GetProperty("plate").GetString());

        var response = await PostDeactivateAsync(client, vehicle.Id, Request("Prodato"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var after = await DriverListRowAsync(client, marko.Id);
        Assert.Equal(JsonValueKind.Null, after.GetProperty("currentVehicle").ValueKind);
        Assert.True(after.GetProperty("isActive").GetBoolean());
    }

    public static TheoryData<string> VersionedActions => new() { "edit", "status", "driver" };

    // A dialog opened at version 1 saves after the deactivation raised the version to 2.
    [Theory]
    [MemberData(nameof(VersionedActions))]
    public async Task A_dialog_opened_before_the_deactivation_gets_409_on_save(string action)
    {
        await using var factory = await CreateFactoryAsync();
        var ana = await SeedDriverAsync(factory, "Ana", "Ilić");
        var vehicle = await SeedVehicleAsync(factory, Plate);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        Assert.Equal(HttpStatusCode.OK, (await PostDeactivateAsync(client, vehicle.Id, Request("Prodato"))).StatusCode);

        var response = await SendVersionedActionAsync(client, action, vehicle.Id, version: 1, driverId: ana.Id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertApiErrorAsync(response, "VEHICLE_VERSION_CONFLICT", ConflictMessage);
        await AssertOnlyTheDeactivationAsync(factory, expectedVersion: 2);
    }

    [Theory]
    [MemberData(nameof(VersionedActions))]
    public async Task A_change_of_a_deactivated_vehicle_with_the_current_version_returns_vehicle_inactive(string action)
    {
        await using var factory = await CreateFactoryAsync();
        var ana = await SeedDriverAsync(factory, "Ana", "Ilić");
        var vehicle = await SeedVehicleAsync(factory, Plate);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        await SeedUserAsync(factory, "admin", [UserRoles.Administrator]);
        using var administratorClient = factory.CreateHttpsClient();
        await SignInAsync(administratorClient, "admin");
        Assert.Equal(
            HttpStatusCode.OK,
            (await PostDeactivateAsync(administratorClient, vehicle.Id, Request("Prodato"))).StatusCode);

        var response = await SendVersionedActionAsync(client, action, vehicle.Id, version: 2, driverId: ana.Id);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "VEHICLE_INACTIVE", InactiveMessage);
        await AssertOnlyTheDeactivationAsync(factory, expectedVersion: 2);
    }

    // The inactive check comes after 404 and 409 (docs/DESIGN.md, "Check order").
    [Theory]
    [MemberData(nameof(VersionedActions))]
    public async Task On_an_inactive_vehicle_unknown_identifier_and_stale_version_come_before_vehicle_inactive(string action)
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedInactiveVehicleAsync(factory, Plate, version: 3);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var unknown = await SendVersionedActionAsync(client, action, 999, version: 3, driverId: null);
        var stale = await SendVersionedActionAsync(client, action, vehicle.Id, version: 2, driverId: null);

        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        await AssertApiErrorAsync(unknown, "VEHICLE_NOT_FOUND", "Vozilo nije pronađeno.");
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        await AssertApiErrorAsync(stale, "VEHICLE_VERSION_CONFLICT", ConflictMessage);
        await AssertInactiveVehicleUnchangedAsync(factory, expectedVersion: 3);
    }

    // What would be a successful no-op on an active vehicle (an unchanged edit, the current
    // status, removing a driver from a vehicle without one) is still refused.
    [Theory]
    [MemberData(nameof(VersionedActions))]
    public async Task An_unchanged_save_of_an_inactive_vehicle_returns_vehicle_inactive(string action)
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedInactiveVehicleAsync(factory, Plate, version: 3);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await SendVersionedActionAsync(client, action, vehicle.Id, version: 3, driverId: null, unchanged: true);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertApiErrorAsync(response, "VEHICLE_INACTIVE", InactiveMessage);
        await AssertInactiveVehicleUnchangedAsync(factory, expectedVersion: 3);
    }

    [Fact]
    public async Task An_edit_of_an_inactive_vehicle_to_a_taken_plate_returns_vehicle_inactive_first()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedInactiveVehicleAsync(factory, Plate, version: 3);
        await SeedVehicleAsync(factory, OtherPlate);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await SendAsync(client, HttpMethod.Put, $"/api/vehicles/{vehicle.Id}", EditBody(OtherPlate, "Iveco", 3));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertApiErrorAsync(response, "VEHICLE_INACTIVE", InactiveMessage);
    }

    // For driver assignment the vehicle's state comes before every driver check.
    [Fact]
    public async Task Assigning_an_unknown_or_taken_driver_to_an_inactive_vehicle_returns_vehicle_inactive()
    {
        await using var factory = await CreateFactoryAsync();
        var jovan = await SeedDriverAsync(factory, "Jovan", "Jović");
        var vehicle = await SeedInactiveVehicleAsync(factory, Plate, version: 3);
        await SeedVehicleAsync(factory, OtherPlate, currentDriverId: jovan.Id);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var unknownDriver = await SendVersionedActionAsync(client, "driver", vehicle.Id, version: 3, driverId: 999);
        var takenDriver = await SendVersionedActionAsync(client, "driver", vehicle.Id, version: 3, driverId: jovan.Id);

        Assert.Equal(HttpStatusCode.BadRequest, unknownDriver.StatusCode);
        await AssertApiErrorAsync(unknownDriver, "VEHICLE_INACTIVE", InactiveMessage);
        Assert.Equal(HttpStatusCode.BadRequest, takenDriver.StatusCode);
        await AssertApiErrorAsync(takenDriver, "VEHICLE_INACTIVE", InactiveMessage);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    // The plate stays taken across all vehicles, inactive ones included (docs/DESIGN.md).
    [Fact]
    public async Task Creating_a_vehicle_with_the_plate_of_an_inactive_vehicle_returns_vehicle_plate_taken()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedInactiveVehicleAsync(factory, Plate, version: 3);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await SendAsync(
            client, HttpMethod.Post, "/api/vehicles", new { plate = "bg253kl", make = "Volvo", model = "FH16", startingMileage = 0 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertApiErrorAsync(response, "VEHICLE_PLATE_TAKEN", $"Vozilo sa registarskom oznakom {Plate} već postoji.");
        Assert.Single(await VehiclesAsync(factory));
    }

    [Fact]
    public async Task Editing_another_vehicle_to_the_plate_of_an_inactive_vehicle_returns_vehicle_plate_taken()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedInactiveVehicleAsync(factory, Plate, version: 3);
        var other = await SeedVehicleAsync(factory, OtherPlate);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await SendAsync(client, HttpMethod.Put, $"/api/vehicles/{other.Id}", EditBody("BG-253 KL", "Iveco", 1));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertApiErrorAsync(response, "VEHICLE_PLATE_TAKEN", $"Vozilo sa registarskom oznakom {Plate} već postoji.");
        var stored = (await VehiclesAsync(factory)).Single(vehicle => vehicle.Id == other.Id);
        Assert.Equal(OtherPlate, stored.RegistrationPlate);
        Assert.Equal(1, stored.Version);
    }

    [Fact]
    public async Task Exhausted_busy_retries_return_503_database_busy_and_commit_nothing()
    {
        await using var factory = await CreateFactoryAsync(busyTimeoutSeconds: 1);
        var vehicle = await SeedVehicleAsync(factory, Plate);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        var token = await GetTokenAsync(client);

        HttpResponseMessage response;
        await using (var writeLock = await AcquireWriteLockAsync(factory.DatabasePath))
        {
            response = await PostDeactivateAsync(client, vehicle.Id, Request("Prodato"), token);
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
            entry => entry.Contains("VehicleDeactivationTransaction exhausted its retry budget after 3 attempts", StringComparison.Ordinal));
        await AssertNothingChangedAsync(factory);
    }

    // The audit insert fails only after the vehicle row is already inactive without its driver,
    // so the deactivation has been written inside the same transaction and must be undone.
    [Fact]
    public async Task Failed_audit_write_after_the_deactivation_leaves_the_vehicle_active_with_its_driver()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var vehicle = await SeedVehicleAsync(factory, Plate, currentDriverId: marko.Id);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        await InstallAuditFailureAfterDeactivationAsync(factory.DatabasePath);

        var response = await PostDeactivateAsync(client, vehicle.Id, Request("Prodato"));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        await AssertApiErrorAsync(response, "UNEXPECTED_ERROR", "Došlo je do neočekivane greške na serveru.");
        Assert.True(AuditFailureWasLogged(factory.LoggerProvider), "The injected audit failure did not fire.");
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.True(stored.IsActive);
        Assert.Equal(marko.Id, stored.CurrentDriverId);
        Assert.Null(stored.DeactivationReason);
        Assert.Null(stored.DeactivatedAtUtc);
        Assert.Null(stored.DeactivatedByUserId);
        Assert.Null(stored.DeactivatedByName);
        Assert.Equal(1, stored.Version);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    private static Dictionary<string, object?> Request(string reason) => new() { ["reason"] = reason };

    private static StringContent Json(string json) => new(json, System.Text.Encoding.UTF8, "application/json");

    private static Dictionary<string, object?> EditBody(string plate, string make, int version) => new()
    {
        ["plate"] = plate,
        ["make"] = make,
        ["model"] = "Daily",
        ["startingMileage"] = 125000,
        ["version"] = version
    };

    /// <summary>
    /// Sends the edit, the status change, or the driver assignment. With <paramref name="unchanged"/>
    /// the request carries the seeded values (an unchanged edit, the current status, no driver).
    /// </summary>
    private static Task<HttpResponseMessage> SendVersionedActionAsync(
        HttpClient client,
        string action,
        int id,
        int version,
        int? driverId,
        bool unchanged = false) =>
        action switch
        {
            "edit" => SendAsync(client, HttpMethod.Put, $"/api/vehicles/{id}", EditBody(Plate, unchanged ? "Iveco" : "Mercedes", version)),
            "status" => SendAsync(
                client,
                HttpMethod.Put,
                $"/api/vehicles/{id}/status",
                new { status = unchanged ? VehicleStatusCodes.Available : VehicleStatusCodes.InService, version }),
            "driver" => SendAsync(client, HttpMethod.Put, $"/api/vehicles/{id}/driver", new { driverId = unchanged ? null : driverId, version }),
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, null)
        };

    /// <summary>The seeded active vehicle keeps its values and version, and nothing was audited.</summary>
    private static async Task AssertNothingChangedAsync(AuthenticationWebApplicationFactory factory)
    {
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.True(stored.IsActive);
        Assert.Null(stored.DeactivationReason);
        Assert.Null(stored.DeactivatedByName);
        Assert.Equal(VehicleStatusCodes.Available, stored.Status.Code);
        Assert.Equal(1, stored.Version);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    /// <summary>After a deactivation through the API, the refused action changed nothing.</summary>
    private static async Task AssertOnlyTheDeactivationAsync(AuthenticationWebApplicationFactory factory, int expectedVersion)
    {
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.False(stored.IsActive);
        Assert.Equal(Plate, stored.RegistrationPlate);
        Assert.Equal("Iveco", stored.Make);
        Assert.Equal(VehicleStatusCodes.Available, stored.Status.Code);
        Assert.Null(stored.CurrentDriverId);
        Assert.Equal(expectedVersion, stored.Version);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal(AuditOperations.VehicleDeactivated, entry.Operation);
    }

    private static async Task AssertInactiveVehicleUnchangedAsync(AuthenticationWebApplicationFactory factory, int expectedVersion)
    {
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.False(stored.IsActive);
        Assert.Equal("Iveco", stored.Make);
        Assert.Equal(VehicleStatusCodes.Available, stored.Status.Code);
        Assert.Null(stored.CurrentDriverId);
        Assert.Equal(expectedVersion, stored.Version);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    private static async Task<JsonElement> DriverListRowAsync(HttpClient client, int driverId)
    {
        var response = await client.GetAsync("/api/drivers");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        return body.RootElement.GetProperty("items").EnumerateArray()
            .Single(row => row.GetProperty("id").GetInt32() == driverId)
            .Clone();
    }

    private static async Task<List<Vehicle>> VehiclesAsync(AuthenticationWebApplicationFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .Vehicles.AsNoTracking().Include(vehicle => vehicle.Status).ToListAsync();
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

    private static Task<HttpResponseMessage> PostDeactivateAsync(
        HttpClient client,
        int id,
        Dictionary<string, object?> body,
        string? token = null,
        bool includeToken = true) =>
        PostDeactivateAsync(client, id, JsonContent.Create(body), token, includeToken);

    private static async Task<HttpResponseMessage> PostDeactivateAsync(
        HttpClient client,
        int id,
        HttpContent content,
        string? token = null,
        bool includeToken = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/vehicles/{id}/deactivate") { Content = content };
        if (includeToken)
        {
            request.Headers.Add("X-CSRF-TOKEN", token ?? await GetTokenAsync(client));
        }

        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object body)
    {
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", await GetTokenAsync(client));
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

    private static async Task<Driver> SeedDriverAsync(AuthenticationWebApplicationFactory factory, string firstName, string lastName)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var driver = new Driver { FirstName = firstName, LastName = lastName };
        dbContext.Drivers.Add(driver);
        await dbContext.SaveChangesAsync();
        return driver;
    }

    // Written directly, so the deactivation is tested without the create endpoint.
    private static async Task<Vehicle> SeedVehicleAsync(
        AuthenticationWebApplicationFactory factory,
        string plate,
        int? currentDriverId = null,
        int version = 1,
        string statusCode = VehicleStatusCodes.Available)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var status = await dbContext.VehicleStatuses.SingleAsync(candidate => candidate.Code == statusCode);
        var vehicle = new Vehicle
        {
            RegistrationPlate = plate,
            Make = "Iveco",
            Model = "Daily",
            StartingMileage = 125000,
            Status = status,
            CurrentDriverId = currentDriverId,
            IsActive = true,
            Version = version
        };
        dbContext.Vehicles.Add(vehicle);
        await dbContext.SaveChangesAsync();
        return vehicle;
    }

    private static async Task<Vehicle> SeedInactiveVehicleAsync(AuthenticationWebApplicationFactory factory, string plate, int version)
    {
        var vehicle = await SeedVehicleAsync(factory, plate, version: version);
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await dbContext.Vehicles.SingleAsync(candidate => candidate.Id == vehicle.Id);
        stored.IsActive = false;
        stored.DeactivationReason = "Prodato";
        stored.DeactivatedAtUtc = new DateTime(2026, 9, 15, 10, 0, 0, DateTimeKind.Utc);
        stored.DeactivatedByUserId = "earlier-administrator";
        stored.DeactivatedByName = "Ana Anić";
        await dbContext.SaveChangesAsync();
        return stored;
    }

    private static async Task SeedUserAsync(
        AuthenticationWebApplicationFactory factory,
        string username,
        string[] roles,
        string firstName = "Ime",
        string lastName = "Prezime",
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
            FirstName = firstName,
            LastName = lastName,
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

    // Fires only when the vehicle row is already inactive, without a driver, at version 2.
    private static async Task InstallAuditFailureAfterDeactivationAsync(string databasePath)
    {
        await using var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        await connection.OpenAsync();
        await ExecuteAsync(
            connection,
            "CREATE TRIGGER FailAuditAfterVehicleDeactivation BEFORE INSERT ON AuditEntries "
            + $"WHEN NEW.Operation = '{AuditOperations.VehicleDeactivated}' AND EXISTS (SELECT 1 FROM Vehicles "
            + "WHERE CAST(Vehicles.Id AS TEXT) = NEW.EntityId AND Vehicles.IsActive = 0 "
            + "AND Vehicles.CurrentDriverId IS NULL AND Vehicles.Version = 2) "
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
