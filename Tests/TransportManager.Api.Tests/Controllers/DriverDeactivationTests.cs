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

public sealed class DriverDeactivationTests
{
    private const string Password = "Privremena1!";
    private const string Username = "korisnik";

    private const string ReasonMessage = "Razlog deaktivacije je obavezan i može imati najviše 500 karaktera.";
    private const string AlreadyInactiveMessage = "Vozač je već neaktivan.";
    private const string InactiveEditMessage = "Neaktivan vozač se ne može menjati. Da biste ga izmenili, ponovo ga aktivirajte.";
    private const string InactiveAssignmentMessage = "Neaktivan vozač se ne može dodeliti vozilu.";
    private const string DriverConflictMessage = "Vozač je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.";
    private const string VehicleConflictMessage = "Vozilo je u međuvremenu izmenjeno. Učitajte ponovo i ponovite izmenu.";

    private const string AuditFailureMessage = "Injected audit write failure after the driver deactivation.";

    private const string Plate = "BG 253-KL";
    private const string OtherPlate = "NS 101-AB";

    [Fact]
    public async Task Administrator_deactivates_a_driver_on_a_vehicle_and_gets_200_with_the_stored_deactivation()
    {
        await using var factory = await CreateFactoryAsync();
        // Versions above 1 and a status other than the default, so a wrong write of any of them shows.
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović", version: 4);
        var vehicle = await SeedVehicleAsync(
            factory, Plate, currentDriverId: marko.Id, version: 3, statusCode: VehicleStatusCodes.InService);
        await SeedUserAsync(factory, Username, [UserRoles.Administrator], "Petar", "Jović");
        var administrator = await FindUserAsync(factory, Username);
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, Username);

        // Spaces around and inside the reason are normalized as for every driver text field.
        var before = DateTime.UtcNow;
        var response = await PostDeactivateAsync(client, marko.Id, Request("  Otišao   iz firme "));
        var after = DateTime.UtcNow;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        using var body = await ReadJsonAsync(response);
        var reply = body.RootElement;
        Assert.Equal(marko.Id, reply.GetProperty("id").GetInt32());
        Assert.False(reply.GetProperty("isActive").GetBoolean());
        var deactivation = reply.GetProperty("deactivation");
        Assert.Equal("Otišao iz firme", deactivation.GetProperty("reason").GetString());
        var deactivatedAtText = deactivation.GetProperty("deactivatedAt").GetString()!;
        Assert.EndsWith("Z", deactivatedAtText, StringComparison.Ordinal);
        var deactivatedAt = DateTime.Parse(deactivatedAtText, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);
        Assert.InRange(deactivatedAt, before, after);
        Assert.Equal("Petar Jović", deactivation.GetProperty("deactivatedByName").GetString());
        Assert.Equal(JsonValueKind.Null, reply.GetProperty("currentVehicle").ValueKind);
        Assert.Equal(5, reply.GetProperty("version").GetInt32());

        var stored = Assert.Single(await DriversAsync(factory));
        Assert.False(stored.IsActive);
        Assert.Equal("Otišao iz firme", stored.DeactivationReason);
        Assert.Equal(deactivatedAt, DateTime.SpecifyKind(stored.DeactivatedAtUtc!.Value, DateTimeKind.Utc));
        Assert.Equal(administrator.Id, stored.DeactivatedByUserId);
        Assert.Equal("Petar Jović", stored.DeactivatedByName);
        Assert.Equal("Marko", stored.FirstName);
        Assert.Equal("Petrović", stored.LastName);
        Assert.Equal(5, stored.Version);

        // The vehicle loses only its driver: still active, same status, version raised by 1.
        var storedVehicle = Assert.Single(await VehiclesAsync(factory));
        Assert.Equal(vehicle.Id, storedVehicle.Id);
        Assert.Null(storedVehicle.CurrentDriverId);
        Assert.True(storedVehicle.IsActive);
        Assert.Equal(VehicleStatusCodes.InService, storedVehicle.Status.Code);
        Assert.Equal(4, storedVehicle.Version);

        var read = await client.GetAsync($"/api/drivers/{marko.Id}");
        Assert.Equal(reply.GetRawText(), (await ReadJsonAsync(read)).RootElement.GetRawText());
    }

    [Fact]
    public async Task Deactivating_a_driver_on_a_vehicle_writes_exactly_the_two_agreed_audit_entries()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var vehicle = await SeedVehicleAsync(factory, Plate, currentDriverId: marko.Id);
        await SeedUserAsync(factory, Username, [UserRoles.Administrator], "Petar", "Jović");
        var administrator = await FindUserAsync(factory, Username);
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, Username);

        var response = await PostDeactivateAsync(client, marko.Id, Request("Otišao"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entries = (await RecoveryTestData.AuditEntriesAsync(factory.Services)).OrderBy(entry => entry.Id).ToList();
        Assert.Equal(2, entries.Count);
        var deactivatedAtUtc = Assert.Single(await DriversAsync(factory)).DeactivatedAtUtc;

        var driverEntry = entries[0];
        Assert.Equal(AuditOperations.DriverDeactivated, driverEntry.Operation);
        Assert.Equal(AuditEntityTypes.Driver, driverEntry.EntityType);
        Assert.Equal(marko.Id.ToString(CultureInfo.InvariantCulture), driverEntry.EntityId);
        Assert.Equal("Petrović Marko", driverEntry.EntityKey);
        Assert.Equal(AuditActorTypes.SignedInUser, driverEntry.ActorType);
        Assert.Equal(administrator.Id, driverEntry.ActorUserId);
        // The audit names the username, while the driver stores the full name (docs/DESIGN.md).
        Assert.Equal(Username, driverEntry.ActorName);
        Assert.Equal(deactivatedAtUtc, driverEntry.OccurredAtUtc);
        Assert.Equal(
            """{"IsActive":{"Old":true,"New":false},"DeactivationReason":{"Old":null,"New":"Otišao"}}""",
            JsonSerializer.Serialize(JsonDocument.Parse(driverEntry.Changes).RootElement, UnescapedJson));

        var vehicleEntry = entries[1];
        Assert.Equal(AuditOperations.VehicleDriverRemovedOnDriverDeactivation, vehicleEntry.Operation);
        Assert.Equal(AuditEntityTypes.Vehicle, vehicleEntry.EntityType);
        Assert.Equal(vehicle.Id.ToString(CultureInfo.InvariantCulture), vehicleEntry.EntityId);
        Assert.Equal(Plate, vehicleEntry.EntityKey);
        Assert.Equal(AuditActorTypes.SignedInUser, vehicleEntry.ActorType);
        Assert.Equal(administrator.Id, vehicleEntry.ActorUserId);
        Assert.Equal(Username, vehicleEntry.ActorName);
        Assert.Equal(deactivatedAtUtc, vehicleEntry.OccurredAtUtc);
        Assert.Equal(
            $$$"""{"CurrentDriver":{"Old":{"Id":{{{marko.Id}}},"Name":"Petrović Marko"},"New":null}}""",
            JsonSerializer.Serialize(JsonDocument.Parse(vehicleEntry.Changes).RootElement, UnescapedJson));
    }

    // A vehicle with another driver shows that nothing but the deactivated driver's row changes.
    [Fact]
    public async Task Deactivating_a_driver_without_a_vehicle_writes_only_driver_deactivated_and_changes_no_vehicle()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var ana = await SeedDriverAsync(factory, "Ana", "Ilić");
        await SeedVehicleAsync(factory, Plate, currentDriverId: ana.Id, version: 3);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        var response = await PostDeactivateAsync(client, marko.Id, Request("Otišao"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(2, body.RootElement.GetProperty("version").GetInt32());
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal(AuditOperations.DriverDeactivated, entry.Operation);
        var storedVehicle = Assert.Single(await VehiclesAsync(factory));
        Assert.Equal(ana.Id, storedVehicle.CurrentDriverId);
        Assert.Equal(3, storedVehicle.Version);
        var storedAna = (await DriversAsync(factory)).Single(driver => driver.Id == ana.Id);
        Assert.True(storedAna.IsActive);
        Assert.Equal(1, storedAna.Version);
    }

    [Theory]
    [InlineData(UserRoles.Operator)]
    [InlineData(UserRoles.Viewer)]
    public async Task Operator_and_viewer_get_an_empty_403_and_nothing_changes(string role)
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        await SeedVehicleAsync(factory, Plate, currentDriverId: marko.Id);
        using var client = await SignInNewUserAsync(factory, role);

        var response = await PostDeactivateAsync(client, marko.Id, Request("Otišao"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        AssertNoStore(response);
        await AssertNothingChangedAsync(factory, marko.Id);
    }

    [Fact]
    public async Task Restricted_session_gets_an_empty_403_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        await SeedVehicleAsync(factory, Plate, currentDriverId: marko.Id);
        await SeedUserAsync(factory, "privremeni", [UserRoles.Administrator], mustChangePassword: true);
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, "privremeni");

        var response = await PostDeactivateAsync(client, marko.Id, Request("Otišao"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        await AssertNothingChangedAsync(factory, marko.Id);
    }

    [Fact]
    public async Task Anonymous_request_gets_an_empty_401_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        await SeedVehicleAsync(factory, Plate, currentDriverId: marko.Id);
        using var client = factory.CreateHttpsClient();

        var response = await PostDeactivateAsync(client, marko.Id, Request("Otišao"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        await AssertNothingChangedAsync(factory, marko.Id);
    }

    [Fact]
    public async Task Missing_or_invalid_antiforgery_token_returns_400_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        await SeedVehicleAsync(factory, Plate, currentDriverId: marko.Id);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        var missing = await PostDeactivateAsync(client, marko.Id, Request("Otišao"), includeToken: false);
        var invalid = await PostDeactivateAsync(client, marko.Id, Request("Otišao"), token: "invalid");

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await AssertNothingChangedAsync(factory, marko.Id);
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
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        await SeedVehicleAsync(factory, Plate, currentDriverId: marko.Id);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        var response = await PostDeactivateAsync(client, marko.Id, Json(json));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = await ReadValidationErrorsAsync(response);
        Assert.Equal(["reason"], errors.Keys);
        Assert.Equal([ReasonMessage], errors["reason"]);
        await AssertNothingChangedAsync(factory, marko.Id);
    }

    // Exactly 500 characters is allowed, also when the spaces around and inside it would make the
    // raw value longer: the limit counts the normalized reason.
    [Theory]
    [InlineData("", "")]
    [InlineData("   ", "   ")]
    public async Task A_reason_of_500_characters_after_normalization_is_accepted(string before, string after)
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        var reason = new string('a', 249) + "     " + new string('b', 250);

        var response = await PostDeactivateAsync(client, marko.Id, Request(before + reason + after));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stored = Assert.Single(await DriversAsync(factory));
        Assert.Equal(new string('a', 249) + " " + new string('b', 250), stored.DeactivationReason);
    }

    [Fact]
    public async Task Unknown_identifier_returns_driver_not_found_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        await SeedVehicleAsync(factory, Plate, currentDriverId: marko.Id);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        var response = await PostDeactivateAsync(client, 999, Request("Otišao"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "DRIVER_NOT_FOUND", "Vozač nije pronađen.");
        await AssertNothingChangedAsync(factory, marko.Id);
    }

    [Fact]
    public async Task Inactive_driver_returns_driver_already_inactive_and_keeps_the_first_deactivation()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedInactiveDriverAsync(factory, "Marko", "Petrović", version: 3);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        var response = await PostDeactivateAsync(client, marko.Id, Request("Opet"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "DRIVER_ALREADY_INACTIVE", AlreadyInactiveMessage);
        var stored = Assert.Single(await DriversAsync(factory));
        Assert.False(stored.IsActive);
        Assert.Equal("Otišao", stored.DeactivationReason);
        Assert.Equal("Ana Anić", stored.DeactivatedByName);
        Assert.Equal(3, stored.Version);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    // Both requests reach the barrier before either transaction begins; the write lock then
    // serializes them, and the second reads the first one's deactivation.
    [Fact]
    public async Task Of_two_concurrent_deactivations_one_succeeds_and_the_other_gets_driver_already_inactive()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        await SeedVehicleAsync(factory, Plate, currentDriverId: marko.Id);
        using var firstClient = await SignInNewUserAsync(factory, UserRoles.Administrator);
        await SeedUserAsync(factory, "drugi", [UserRoles.Administrator], "Drugi", "Administrator");
        using var secondClient = factory.CreateHttpsClient();
        await SignInAsync(secondClient, "drugi");
        var firstToken = await GetTokenAsync(firstClient);
        var secondToken = await GetTokenAsync(secondClient);

        factory.TransactionBarrier.Arm(participantCount: 2);
        var responses = await Task.WhenAll(
            PostDeactivateAsync(firstClient, marko.Id, Request("Prvi razlog"), firstToken),
            PostDeactivateAsync(secondClient, marko.Id, Request("Drugi razlog"), secondToken));

        Assert.True(factory.TransactionBarrier.Released);
        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.BadRequest],
            responses.Select(response => response.StatusCode).Order());
        var winnerIndex = responses[0].StatusCode == HttpStatusCode.OK ? 0 : 1;
        await AssertApiErrorAsync(responses[1 - winnerIndex], "DRIVER_ALREADY_INACTIVE", AlreadyInactiveMessage);
        var stored = Assert.Single(await DriversAsync(factory));
        Assert.Equal(winnerIndex == 0 ? "Prvi razlog" : "Drugi razlog", stored.DeactivationReason);
        Assert.Equal(2, stored.Version);
        Assert.Equal(2, Assert.Single(await VehiclesAsync(factory)).Version);
        Assert.Equal(2, (await RecoveryTestData.AuditEntriesAsync(factory.Services)).Count);
    }

    // Deactivation uses no version: an edit made in the meantime does not block it.
    [Fact]
    public async Task An_edit_made_in_the_meantime_does_not_block_the_deactivation()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        var edit = await SendAsync(client, HttpMethod.Put, $"/api/drivers/{marko.Id}", DriverEditBody("Mirko", version: 1));
        var response = await PostDeactivateAsync(client, marko.Id, Request("Otišao"));

        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stored = Assert.Single(await DriversAsync(factory));
        Assert.False(stored.IsActive);
        Assert.Equal("Mirko", stored.FirstName);
        Assert.Equal(3, stored.Version);
    }

    public static TheoryData<string> VersionedVehicleActions => new() { "edit", "status", "driver" };

    // A vehicle dialog opened at version 1 saves after the automatic removal raised the version to 2.
    [Theory]
    [MemberData(nameof(VersionedVehicleActions))]
    public async Task A_vehicle_dialog_opened_before_the_deactivation_gets_409_on_save(string action)
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var ana = await SeedDriverAsync(factory, "Ana", "Ilić");
        var vehicle = await SeedVehicleAsync(factory, Plate, currentDriverId: marko.Id);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        Assert.Equal(HttpStatusCode.OK, (await PostDeactivateAsync(client, marko.Id, Request("Otišao"))).StatusCode);

        var response = await SendVersionedVehicleActionAsync(client, action, vehicle.Id, version: 1, driverId: ana.Id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertApiErrorAsync(response, "VEHICLE_VERSION_CONFLICT", VehicleConflictMessage);
        var storedVehicle = Assert.Single(await VehiclesAsync(factory));
        Assert.Null(storedVehicle.CurrentDriverId);
        Assert.Equal("Iveco", storedVehicle.Make);
        Assert.Equal(VehicleStatusCodes.Available, storedVehicle.Status.Code);
        Assert.Equal(2, storedVehicle.Version);
        Assert.Equal(2, (await RecoveryTestData.AuditEntriesAsync(factory.Services)).Count);
    }

    [Fact]
    public async Task The_vehicle_list_read_again_shows_the_vehicle_without_the_driver()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var vehicle = await SeedVehicleAsync(factory, Plate, currentDriverId: marko.Id);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        var before = await VehicleListRowAsync(client, vehicle.Id);
        Assert.Equal(marko.Id, before.GetProperty("currentDriver").GetProperty("id").GetInt32());

        var response = await PostDeactivateAsync(client, marko.Id, Request("Otišao"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var after = await VehicleListRowAsync(client, vehicle.Id);
        Assert.Equal(JsonValueKind.Null, after.GetProperty("currentDriver").ValueKind);
        Assert.Equal(2, after.GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task Editing_the_deactivated_driver_with_the_current_version_returns_driver_inactive()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        await SeedUserAsync(factory, "admin", [UserRoles.Administrator]);
        using var administratorClient = factory.CreateHttpsClient();
        await SignInAsync(administratorClient, "admin");
        Assert.Equal(HttpStatusCode.OK, (await PostDeactivateAsync(administratorClient, marko.Id, Request("Otišao"))).StatusCode);

        var response = await SendAsync(client, HttpMethod.Put, $"/api/drivers/{marko.Id}", DriverEditBody("Mirko", version: 2));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "DRIVER_INACTIVE", InactiveEditMessage);
        var stored = Assert.Single(await DriversAsync(factory));
        Assert.Equal("Marko", stored.FirstName);
        Assert.Equal(2, stored.Version);
        Assert.Equal(AuditOperations.DriverDeactivated, Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services)).Operation);
    }

    // The inactive check comes after 404 and 409, and an unchanged save is refused too.
    [Fact]
    public async Task On_an_inactive_driver_unknown_identifier_and_stale_version_come_before_driver_inactive()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedInactiveDriverAsync(factory, "Marko", "Petrović", version: 3);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var unknown = await SendAsync(client, HttpMethod.Put, "/api/drivers/999", DriverEditBody("Mirko", version: 3));
        var stale = await SendAsync(client, HttpMethod.Put, $"/api/drivers/{marko.Id}", DriverEditBody("Mirko", version: 2));
        var unchanged = await SendAsync(client, HttpMethod.Put, $"/api/drivers/{marko.Id}", DriverEditBody("Marko", version: 3));

        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        await AssertApiErrorAsync(unknown, "DRIVER_NOT_FOUND", "Vozač nije pronađen.");
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        await AssertApiErrorAsync(stale, "DRIVER_VERSION_CONFLICT", DriverConflictMessage);
        Assert.Equal(HttpStatusCode.BadRequest, unchanged.StatusCode);
        await AssertApiErrorAsync(unchanged, "DRIVER_INACTIVE", InactiveEditMessage);
        var stored = Assert.Single(await DriversAsync(factory));
        Assert.Equal("Marko", stored.FirstName);
        Assert.Equal(3, stored.Version);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Fact]
    public async Task Assigning_an_inactive_driver_returns_driver_inactive_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedInactiveDriverAsync(factory, "Marko", "Petrović", version: 3);
        var vehicle = await SeedVehicleAsync(factory, Plate, version: 2);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await SendAsync(
            client, HttpMethod.Put, $"/api/vehicles/{vehicle.Id}/driver", new { driverId = marko.Id, version = 2 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "DRIVER_INACTIVE", InactiveAssignmentMessage);
        var storedVehicle = Assert.Single(await VehiclesAsync(factory));
        Assert.Null(storedVehicle.CurrentDriverId);
        Assert.Equal(2, storedVehicle.Version);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    // Assignment order (docs/DESIGN.md): vehicle exists, version, vehicle active, driver exists,
    // driver active, driver on no other vehicle. The inactive driver is put on another vehicle
    // directly, a state the API never produces, only to show that the inactive check comes first.
    [Fact]
    public async Task Assignment_checks_the_inactive_driver_after_the_version_and_before_another_vehicle()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedInactiveDriverAsync(factory, "Marko", "Petrović", version: 3);
        var vehicle = await SeedVehicleAsync(factory, Plate, version: 2);
        await SeedVehicleAsync(factory, OtherPlate, currentDriverId: marko.Id);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var stale = await SendAsync(
            client, HttpMethod.Put, $"/api/vehicles/{vehicle.Id}/driver", new { driverId = marko.Id, version = 1 });
        var onAnotherVehicle = await SendAsync(
            client, HttpMethod.Put, $"/api/vehicles/{vehicle.Id}/driver", new { driverId = marko.Id, version = 2 });

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        await AssertApiErrorAsync(stale, "VEHICLE_VERSION_CONFLICT", VehicleConflictMessage);
        Assert.Equal(HttpStatusCode.BadRequest, onAnotherVehicle.StatusCode);
        await AssertApiErrorAsync(onAnotherVehicle, "DRIVER_INACTIVE", InactiveAssignmentMessage);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Fact]
    public async Task Creating_a_vehicle_with_an_inactive_driver_returns_driver_inactive_and_saves_nothing()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedInactiveDriverAsync(factory, "Marko", "Petrović", version: 3);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await SendAsync(client, HttpMethod.Post, "/api/vehicles", CreateBody(Plate, marko.Id));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "DRIVER_INACTIVE", InactiveAssignmentMessage);
        Assert.Empty(await VehiclesAsync(factory));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    // Creation order (docs/DESIGN.md, "Vehicle creation check order"): a taken plate wins over the
    // inactive driver, and the inactive driver comes before another vehicle (set up directly, as above).
    [Fact]
    public async Task Creation_checks_the_inactive_driver_after_the_plate_and_before_another_vehicle()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedInactiveDriverAsync(factory, "Marko", "Petrović", version: 3);
        await SeedVehicleAsync(factory, OtherPlate, currentDriverId: marko.Id);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var takenPlate = await SendAsync(client, HttpMethod.Post, "/api/vehicles", CreateBody("ns-101 ab", marko.Id));
        var onAnotherVehicle = await SendAsync(client, HttpMethod.Post, "/api/vehicles", CreateBody(Plate, marko.Id));

        Assert.Equal(HttpStatusCode.BadRequest, takenPlate.StatusCode);
        await AssertApiErrorAsync(takenPlate, "VEHICLE_PLATE_TAKEN", $"Vozilo sa registarskom oznakom {OtherPlate} već postoji.");
        Assert.Equal(HttpStatusCode.BadRequest, onAnotherVehicle.StatusCode);
        await AssertApiErrorAsync(onAnotherVehicle, "DRIVER_INACTIVE", InactiveAssignmentMessage);
        Assert.Single(await VehiclesAsync(factory));
    }

    // The create passes its early checks while the driver is still active; the test then waits
    // until the create is about to begin its transaction (the barrier released it), deactivates the
    // driver under the write lock the test holds, and commits. The create's transaction must see it.
    [Fact]
    public async Task A_driver_deactivated_after_the_create_checks_is_still_refused_inside_the_transaction()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var token = await GetTokenAsync(client);

        HttpResponseMessage response;
        await using (var writeLock = await AcquireWriteLockAsync(factory.DatabasePath))
        {
            factory.TransactionBarrier.Arm(participantCount: 1);
            var create = SendAsync(client, HttpMethod.Post, "/api/vehicles", CreateBody(Plate, marko.Id), token);
            await WaitUntilAsync(() => factory.TransactionBarrier.Released || create.IsCompleted);
            Assert.False(create.IsCompleted, "The create finished before it reached its transaction.");

            await ExecuteAsync(
                writeLock,
                $"UPDATE Drivers SET IsActive = 0, DeactivationReason = 'Otišao', Version = 2 WHERE Id = {marko.Id};");
            await ExecuteAsync(writeLock, "COMMIT;");
            response = await create;
        }

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertApiErrorAsync(response, "DRIVER_INACTIVE", InactiveAssignmentMessage);
        Assert.Empty(await VehiclesAsync(factory));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    // An inactive driver is set up directly as a vehicle's own driver, a state the API never
    // produces, so the filter is shown for both branches of the picker rule.
    [Fact]
    public async Task The_assignable_list_never_contains_an_inactive_driver()
    {
        await using var factory = await CreateFactoryAsync();
        var ana = await SeedDriverAsync(factory, "Ana", "Ilić");
        var marko = await SeedInactiveDriverAsync(factory, "Marko", "Petrović", version: 2);
        var jovan = await SeedInactiveDriverAsync(factory, "Jovan", "Jović", version: 2);
        var vehicle = await SeedVehicleAsync(factory, Plate, currentDriverId: jovan.Id);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        var withoutVehicle = await AssignableIdsAsync(client, "/api/drivers/assignable");
        var withVehicle = await AssignableIdsAsync(client, $"/api/drivers/assignable?vehicleId={vehicle.Id}");

        Assert.Equal([ana.Id], withoutVehicle);
        Assert.Equal([ana.Id], withVehicle);
        Assert.DoesNotContain(marko.Id, withVehicle);
    }

    [Fact]
    public async Task Exhausted_busy_retries_return_503_database_busy_and_commit_nothing()
    {
        await using var factory = await CreateFactoryAsync(busyTimeoutSeconds: 1);
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        await SeedVehicleAsync(factory, Plate, currentDriverId: marko.Id);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        var token = await GetTokenAsync(client);

        HttpResponseMessage response;
        await using (var writeLock = await AcquireWriteLockAsync(factory.DatabasePath))
        {
            response = await PostDeactivateAsync(client, marko.Id, Request("Otišao"), token);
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
            entry => entry.Contains("DriverDeactivationTransaction exhausted its retry budget after 3 attempts", StringComparison.Ordinal));
        await AssertNothingChangedAsync(factory, marko.Id);
    }

    // The last write of the transaction fails: the driver row, the vehicle row, and the first audit
    // entry have all been written by then, and every one of them must be undone.
    [Fact]
    public async Task Failed_vehicle_audit_write_leaves_the_driver_active_on_the_vehicle()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        await SeedVehicleAsync(factory, Plate, currentDriverId: marko.Id);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        await InstallAuditFailureAfterDriverRemovalAsync(factory.DatabasePath);

        var response = await PostDeactivateAsync(client, marko.Id, Request("Otišao"));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        await AssertApiErrorAsync(response, "UNEXPECTED_ERROR", "Došlo je do neočekivane greške na serveru.");
        Assert.True(AuditFailureWasLogged(factory.LoggerProvider), "The injected audit failure did not fire.");
        await AssertNothingChangedAsync(factory, marko.Id);
    }

    private static readonly JsonSerializerOptions UnescapedJson = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static Dictionary<string, object?> Request(string reason) => new() { ["reason"] = reason };

    private static StringContent Json(string json) => new(json, System.Text.Encoding.UTF8, "application/json");

    private static Dictionary<string, object?> DriverEditBody(string firstName, int version) => new()
    {
        ["firstName"] = firstName,
        ["lastName"] = "Petrović",
        ["version"] = version
    };

    private static Dictionary<string, object?> CreateBody(string plate, int driverId) => new()
    {
        ["plate"] = plate,
        ["make"] = "Volvo",
        ["model"] = "FH16",
        ["startingMileage"] = 0,
        ["driverId"] = driverId
    };

    private static Dictionary<string, object?> VehicleEditBody(int version) => new()
    {
        ["plate"] = Plate,
        ["make"] = "Mercedes",
        ["model"] = "Daily",
        ["startingMileage"] = 125000,
        ["version"] = version
    };

    private static Task<HttpResponseMessage> SendVersionedVehicleActionAsync(
        HttpClient client,
        string action,
        int id,
        int version,
        int driverId) =>
        action switch
        {
            "edit" => SendAsync(client, HttpMethod.Put, $"/api/vehicles/{id}", VehicleEditBody(version)),
            "status" => SendAsync(
                client, HttpMethod.Put, $"/api/vehicles/{id}/status", new { status = VehicleStatusCodes.InService, version }),
            "driver" => SendAsync(client, HttpMethod.Put, $"/api/vehicles/{id}/driver", new { driverId, version }),
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, null)
        };

    /// <summary>The seeded driver is still active on the seeded vehicle, both at version 1, and nothing was audited.</summary>
    private static async Task AssertNothingChangedAsync(AuthenticationWebApplicationFactory factory, int driverId)
    {
        var stored = (await DriversAsync(factory)).Single(driver => driver.Id == driverId);
        Assert.True(stored.IsActive);
        Assert.Null(stored.DeactivationReason);
        Assert.Null(stored.DeactivatedAtUtc);
        Assert.Null(stored.DeactivatedByUserId);
        Assert.Null(stored.DeactivatedByName);
        Assert.Equal(1, stored.Version);
        foreach (var vehicle in await VehiclesAsync(factory))
        {
            Assert.Equal(driverId, vehicle.CurrentDriverId);
            Assert.Equal(1, vehicle.Version);
        }

        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    private static async Task<List<int>> AssignableIdsAsync(HttpClient client, string path)
    {
        var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        return body.RootElement.EnumerateArray().Select(driver => driver.GetProperty("id").GetInt32()).ToList();
    }

    private static async Task<JsonElement> VehicleListRowAsync(HttpClient client, int vehicleId)
    {
        var response = await client.GetAsync("/api/vehicles");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        return body.RootElement.GetProperty("items").EnumerateArray()
            .Single(row => row.GetProperty("id").GetInt32() == vehicleId)
            .Clone();
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!condition())
        {
            await Task.Delay(10, timeout.Token);
        }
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
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/drivers/{id}/deactivate") { Content = content };
        if (includeToken)
        {
            request.Headers.Add("X-CSRF-TOKEN", token ?? await GetTokenAsync(client));
        }

        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpMethod method,
        string path,
        object body,
        string? token = null)
    {
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", token ?? await GetTokenAsync(client));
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

    private static async Task<Driver> SeedDriverAsync(
        AuthenticationWebApplicationFactory factory,
        string firstName,
        string lastName,
        int version = 1)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var driver = new Driver { FirstName = firstName, LastName = lastName, Version = version };
        dbContext.Drivers.Add(driver);
        await dbContext.SaveChangesAsync();
        return driver;
    }

    private static async Task<Driver> SeedInactiveDriverAsync(
        AuthenticationWebApplicationFactory factory,
        string firstName,
        string lastName,
        int version)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var driver = new Driver
        {
            FirstName = firstName,
            LastName = lastName,
            IsActive = false,
            DeactivationReason = "Otišao",
            DeactivatedAtUtc = new DateTime(2026, 9, 15, 10, 0, 0, DateTimeKind.Utc),
            DeactivatedByUserId = "earlier-administrator",
            DeactivatedByName = "Ana Anić",
            Version = version
        };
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

    // Fires only when the driver row is already inactive and the vehicle row is already without the
    // driver at version 2, so both earlier writes of the transaction are proven to have happened.
    private static async Task InstallAuditFailureAfterDriverRemovalAsync(string databasePath)
    {
        await using var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        await connection.OpenAsync();
        await ExecuteAsync(
            connection,
            "CREATE TRIGGER FailAuditAfterDriverRemoval BEFORE INSERT ON AuditEntries "
            + $"WHEN NEW.Operation = '{AuditOperations.VehicleDriverRemovedOnDriverDeactivation}' "
            + "AND EXISTS (SELECT 1 FROM Vehicles WHERE CAST(Vehicles.Id AS TEXT) = NEW.EntityId "
            + "AND Vehicles.CurrentDriverId IS NULL AND Vehicles.Version = 2) "
            + "AND EXISTS (SELECT 1 FROM Drivers WHERE Drivers.IsActive = 0 AND Drivers.Version = 2) "
            + $"AND EXISTS (SELECT 1 FROM AuditEntries WHERE Operation = '{AuditOperations.DriverDeactivated}') "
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
