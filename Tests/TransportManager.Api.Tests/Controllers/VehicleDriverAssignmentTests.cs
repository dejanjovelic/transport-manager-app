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

public sealed class VehicleDriverAssignmentTests
{
    private const string Password = "Privremena1!";
    private const string Username = "korisnik";

    private const string VersionMessage = "Verzija vozila je obavezna.";
    private const string ConflictMessage = "Vozilo je u međuvremenu izmenjeno. Učitajte ponovo i ponovite izmenu.";

    private const string AuditFailureMessage = "Injected audit write failure after the vehicle driver change.";

    private const string Plate = "NS 101-AB";
    private const string OtherPlate = "BG 253-KL";

    // Assign to an empty vehicle, replace, then remove: each raises the version by 1 and writes one
    // entry, and the reply, the stored row, and a fresh read agree.
    [Theory]
    [InlineData(UserRoles.Operator)]
    [InlineData(UserRoles.Administrator)]
    public async Task Operator_and_administrator_assign_replace_and_remove_a_driver(string role)
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var ana = await SeedDriverAsync(factory, "Ana", "Ilić");
        var vehicle = await SeedVehicleAsync(factory, Plate, version: 4);
        using var client = await SignInNewUserAsync(factory, role);

        var assigned = await PutDriverAsync(client, vehicle.Id, Request(marko.Id, version: 4));

        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);
        AssertNoStore(assigned);
        using (var body = await ReadJsonAsync(assigned))
        {
            var reply = body.RootElement;
            Assert.Equal(vehicle.Id, reply.GetProperty("id").GetInt32());
            Assert.Equal(5, reply.GetProperty("version").GetInt32());
            AssertCurrentDriver(reply, marko.Id, "Marko", "Petrović");
            var read = await client.GetAsync($"/api/vehicles/{vehicle.Id}");
            Assert.Equal(reply.GetRawText(), (await ReadJsonAsync(read)).RootElement.GetRawText());
        }

        Assert.Equal((marko.Id, 5), await StoredAssignmentAsync(factory, vehicle.Id));

        var replaced = await PutDriverAsync(client, vehicle.Id, Request(ana.Id, version: 5));

        Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);
        using (var body = await ReadJsonAsync(replaced))
        {
            Assert.Equal(6, body.RootElement.GetProperty("version").GetInt32());
            AssertCurrentDriver(body.RootElement, ana.Id, "Ana", "Ilić");
        }

        Assert.Equal((ana.Id, 6), await StoredAssignmentAsync(factory, vehicle.Id));

        var removed = await PutDriverAsync(client, vehicle.Id, Request(null, version: 6));

        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        using (var body = await ReadJsonAsync(removed))
        {
            Assert.Equal(7, body.RootElement.GetProperty("version").GetInt32());
            Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("currentDriver").ValueKind);
        }

        Assert.Equal(((int?)null, 7), await StoredAssignmentAsync(factory, vehicle.Id));

        var actor = await FindUserAsync(factory, Username);
        var entries = (await RecoveryTestData.AuditEntriesAsync(factory.Services)).OrderBy(entry => entry.Id).ToList();
        Assert.Equal(3, entries.Count);
        Assert.All(entries, entry =>
        {
            Assert.Equal(AuditOperations.VehicleDriverChanged, entry.Operation);
            Assert.Equal(AuditEntityTypes.Vehicle, entry.EntityType);
            Assert.Equal(vehicle.Id.ToString(CultureInfo.InvariantCulture), entry.EntityId);
            Assert.Equal(Plate, entry.EntityKey);
            Assert.Equal(AuditActorTypes.SignedInUser, entry.ActorType);
            Assert.Equal(actor.Id, entry.ActorUserId);
            Assert.Equal(Username, entry.ActorName);
        });
        Assert.Equal(
            [
                DriverChange(null, Reference(marko, "Petrović Marko")),
                DriverChange(Reference(marko, "Petrović Marko"), Reference(ana, "Ilić Ana")),
                DriverChange(Reference(ana, "Ilić Ana"), null)
            ],
            entries.Select(entry => Readable(entry.Changes)));
    }

    // The replaced driver is free again: the driver shape shows no vehicle, and the driver can be
    // assigned to another vehicle. The vehicle that keeps its driver is never touched.
    [Fact]
    public async Task Replacing_a_driver_frees_the_old_one_and_changes_no_other_vehicle()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var ana = await SeedDriverAsync(factory, "Ana", "Ilić");
        var jovan = await SeedDriverAsync(factory, "Jovan", "Jović");
        var vehicle = await SeedVehicleAsync(factory, Plate, currentDriverId: marko.Id);
        var other = await SeedVehicleAsync(factory, OtherPlate, currentDriverId: jovan.Id, version: 3);
        var third = await SeedVehicleAsync(factory, "KG 555-CC");
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        Assert.Equal(HttpStatusCode.OK, (await PutDriverAsync(client, vehicle.Id, Request(ana.Id, version: 1))).StatusCode);

        using (var markoBody = await ReadJsonAsync(await client.GetAsync($"/api/drivers/{marko.Id}")))
        {
            Assert.Equal(JsonValueKind.Null, markoBody.RootElement.GetProperty("currentVehicle").ValueKind);
        }

        using (var anaBody = await ReadJsonAsync(await client.GetAsync($"/api/drivers/{ana.Id}")))
        {
            var currentVehicle = anaBody.RootElement.GetProperty("currentVehicle");
            Assert.Equal(["id", "plate"], currentVehicle.EnumerateObject().Select(property => property.Name));
            Assert.Equal(vehicle.Id, currentVehicle.GetProperty("id").GetInt32());
            Assert.Equal(Plate, currentVehicle.GetProperty("plate").GetString());
        }

        Assert.Equal((jovan.Id, 3), await StoredAssignmentAsync(factory, other.Id));
        Assert.Equal(HttpStatusCode.OK, (await PutDriverAsync(client, third.Id, Request(marko.Id, version: 1))).StatusCode);
        Assert.Equal((marko.Id, 2), await StoredAssignmentAsync(factory, third.Id));
    }

    // The driver list shows the plate once it is read again (docs/DESIGN.md, driver list `Vozilo`).
    [Fact]
    public async Task Driver_list_shows_the_new_plate_after_an_assignment()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var vehicle = await SeedVehicleAsync(factory, Plate);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        Assert.Equal(HttpStatusCode.OK, (await PutDriverAsync(client, vehicle.Id, Request(marko.Id, version: 1))).StatusCode);

        using var list = await ReadJsonAsync(await client.GetAsync("/api/drivers"));
        var item = Assert.Single(list.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(Plate, item.GetProperty("currentVehicle").GetProperty("plate").GetString());
        using var vehicles = await ReadJsonAsync(await client.GetAsync("/api/vehicles"));
        var row = Assert.Single(vehicles.RootElement.GetProperty("items").EnumerateArray());
        AssertCurrentDriver(row, marko.Id, "Marko", "Petrović");
    }

    [Fact]
    public async Task Viewer_gets_an_empty_403_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var vehicle = await SeedVehicleAsync(factory, Plate);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        var response = await PutDriverAsync(client, vehicle.Id, Request(marko.Id, version: 1));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        AssertNoStore(response);
        await AssertUnchangedAsync(factory, vehicle.Id, expectedDriverId: null);
    }

    [Fact]
    public async Task Restricted_session_gets_an_empty_403_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var vehicle = await SeedVehicleAsync(factory, Plate);
        await SeedUserAsync(factory, "privremeni", [UserRoles.Administrator], mustChangePassword: true);
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, "privremeni");

        var response = await PutDriverAsync(client, vehicle.Id, Request(marko.Id, version: 1));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        await AssertUnchangedAsync(factory, vehicle.Id, expectedDriverId: null);
    }

    [Fact]
    public async Task Anonymous_request_gets_an_empty_401_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var vehicle = await SeedVehicleAsync(factory, Plate);
        using var client = factory.CreateHttpsClient();

        var response = await PutDriverAsync(client, vehicle.Id, Request(marko.Id, version: 1));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        await AssertUnchangedAsync(factory, vehicle.Id, expectedDriverId: null);
    }

    [Fact]
    public async Task Missing_or_invalid_antiforgery_token_returns_400_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var vehicle = await SeedVehicleAsync(factory, Plate);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var missing = await PutDriverAsync(client, vehicle.Id, Request(marko.Id, version: 1), includeToken: false);
        var invalid = await PutDriverAsync(client, vehicle.Id, Request(marko.Id, version: 1), token: "invalid");

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await AssertUnchangedAsync(factory, vehicle.Id, expectedDriverId: null);
    }

    // The driver is never moved automatically: the other vehicle keeps the driver, and the edited
    // vehicle keeps its own (docs/DESIGN.md, one vehicle per driver).
    [Fact]
    public async Task Driver_on_another_vehicle_returns_driver_already_assigned_naming_its_plate_and_changes_nothing()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var ana = await SeedDriverAsync(factory, "Ana", "Ilić");
        var other = await SeedVehicleAsync(factory, OtherPlate, currentDriverId: marko.Id, version: 2);
        var vehicle = await SeedVehicleAsync(factory, Plate, currentDriverId: ana.Id);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutDriverAsync(client, vehicle.Id, Request(marko.Id, version: 1));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "DRIVER_ALREADY_ASSIGNED", "Vozač je već dodeljen vozilu BG 253-KL.");
        Assert.Equal((marko.Id, 2), await StoredAssignmentAsync(factory, other.Id));
        await AssertUnchangedAsync(factory, vehicle.Id, expectedDriverId: ana.Id);
        // The ordinary check refuses it before any write, so no database error is logged; only a
        // race past the check reaches the unique index.
        Assert.DoesNotContain(
            factory.LoggerProvider.Records,
            record => record.Level >= Microsoft.Extensions.Logging.LogLevel.Error
                && record.Category.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
    }

    // Both requests reach the barrier before either transaction begins; the write lock then
    // serializes them, and the second sees the first one's driver.
    [Fact]
    public async Task Concurrent_assignments_of_one_driver_produce_one_200_and_one_driver_already_assigned()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var first = await SeedVehicleAsync(factory, Plate);
        var second = await SeedVehicleAsync(factory, OtherPlate);
        using var firstClient = await SignInNewUserAsync(factory, UserRoles.Operator);
        await SeedUserAsync(factory, "drugi", [UserRoles.Administrator]);
        using var secondClient = factory.CreateHttpsClient();
        await SignInAsync(secondClient, "drugi");
        var firstToken = await GetTokenAsync(firstClient);
        var secondToken = await GetTokenAsync(secondClient);

        factory.TransactionBarrier.Arm(participantCount: 2);
        var responses = await Task.WhenAll(
            PutDriverAsync(firstClient, first.Id, Request(marko.Id, version: 1), firstToken),
            PutDriverAsync(secondClient, second.Id, Request(marko.Id, version: 1), secondToken));

        Assert.True(factory.TransactionBarrier.Released);
        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.BadRequest],
            responses.Select(response => response.StatusCode).Order());
        var winnerIndex = responses[0].StatusCode == HttpStatusCode.OK ? 0 : 1;
        var winnerPlate = winnerIndex == 0 ? Plate : OtherPlate;
        await AssertApiErrorAsync(
            responses[1 - winnerIndex],
            "DRIVER_ALREADY_ASSIGNED",
            $"Vozač je već dodeljen vozilu {winnerPlate}.");
        var holders = (await VehiclesAsync(factory)).Where(vehicle => vehicle.CurrentDriverId == marko.Id).ToList();
        Assert.Equal(winnerPlate, Assert.Single(holders).RegistrationPlate);
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.DoesNotContain(
            factory.LoggerProvider.Records,
            record => record.Level >= Microsoft.Extensions.Logging.LogLevel.Error
                && record.Category.EndsWith("ApiExceptionHandler", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Unknown_vehicle_returns_404_vehicle_not_found()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var vehicle = await SeedVehicleAsync(factory, Plate);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutDriverAsync(client, vehicle.Id + 100, Request(marko.Id, version: 1));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        await AssertApiErrorAsync(response, "VEHICLE_NOT_FOUND", "Vozilo nije pronađeno.");
        await AssertUnchangedAsync(factory, vehicle.Id, expectedDriverId: null);
    }

    [Fact]
    public async Task Unknown_driver_returns_404_driver_not_found()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var vehicle = await SeedVehicleAsync(factory, Plate, currentDriverId: marko.Id);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutDriverAsync(client, vehicle.Id, Request(marko.Id + 100, version: 1));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        await AssertApiErrorAsync(response, "DRIVER_NOT_FOUND", "Vozač nije pronađen.");
        await AssertUnchangedAsync(factory, vehicle.Id, expectedDriverId: marko.Id);
    }

    // A stale version is refused before the driver checks and before the no-op rule, so the four
    // requests below all get 409 although each would otherwise fail later or change nothing.
    public static TheoryData<string> StaleRequests() =>
        ["unknown driver", "driver on another vehicle", "current driver again", "remove from a vehicle without one"];

    [Theory]
    [MemberData(nameof(StaleRequests))]
    public async Task Stale_version_returns_409_before_the_driver_checks_and_the_no_op_rule(string kind)
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var ana = await SeedDriverAsync(factory, "Ana", "Ilić");
        await SeedVehicleAsync(factory, OtherPlate, currentDriverId: ana.Id);
        var currentDriverId = kind == "remove from a vehicle without one" ? (int?)null : marko.Id;
        var vehicle = await SeedVehicleAsync(factory, Plate, currentDriverId: currentDriverId, version: 3);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        int? chosen = kind switch
        {
            "unknown driver" => marko.Id + 100,
            "driver on another vehicle" => ana.Id,
            "current driver again" => marko.Id,
            _ => null
        };

        var response = await PutDriverAsync(client, vehicle.Id, Request(chosen, version: 2));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertApiErrorAsync(response, "VEHICLE_VERSION_CONFLICT", ConflictMessage);
        Assert.Equal((currentDriverId, 3), await StoredAssignmentAsync(factory, vehicle.Id));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    // An unknown vehicle comes before a stale version and an unknown driver.
    [Fact]
    public async Task Unknown_vehicle_comes_before_every_other_check()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, Plate);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutDriverAsync(client, vehicle.Id + 100, Request(999, version: 7));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        await AssertApiErrorAsync(response, "VEHICLE_NOT_FOUND", "Vozilo nije pronađeno.");
    }

    // Choosing the current driver writes nothing: the same version, no entry, and the reply is the
    // unchanged vehicle with its driver (docs/DESIGN.md, the no-op rule of `Dodeli vozača`).
    [Fact]
    public async Task Choosing_the_current_driver_returns_200_with_the_same_version_and_writes_no_entry()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var vehicle = await SeedVehicleAsync(factory, Plate, currentDriverId: marko.Id, version: 3);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutDriverAsync(client, vehicle.Id, Request(marko.Id, version: 3));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(3, body.RootElement.GetProperty("version").GetInt32());
        AssertCurrentDriver(body.RootElement, marko.Id, "Marko", "Petrović");
        await AssertUnchangedAsync(factory, vehicle.Id, expectedDriverId: marko.Id, expectedVersion: 3);
    }

    // Both an explicit null and an absent driverId mean "no driver".
    [Theory]
    [InlineData("""{"driverId":null,"version":3}""")]
    [InlineData("""{"version":3}""")]
    public async Task Removing_from_a_vehicle_without_a_driver_returns_200_with_the_same_version_and_writes_no_entry(string json)
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, Plate, version: 3);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutDriverAsync(client, vehicle.Id, Json(json));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(3, body.RootElement.GetProperty("version").GetInt32());
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("currentDriver").ValueKind);
        await AssertUnchangedAsync(factory, vehicle.Id, expectedDriverId: null, expectedVersion: 3);
    }

    [Fact]
    public async Task Absent_driver_id_removes_the_current_driver()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var vehicle = await SeedVehicleAsync(factory, Plate, currentDriverId: marko.Id);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutDriverAsync(client, vehicle.Id, Json("""{"version":1}"""));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(((int?)null, 2), await StoredAssignmentAsync(factory, vehicle.Id));
    }

    [Theory]
    [InlineData("""{"driverId":1}""")]
    [InlineData("""{"driverId":1,"version":null}""")]
    public async Task Missing_version_is_a_field_error_not_a_conflict(string json)
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, Plate);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutDriverAsync(client, vehicle.Id, Json(json));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = await ReadValidationErrorsAsync(response);
        Assert.Equal(["version"], errors.Keys);
        Assert.Equal([VersionMessage], errors["version"]);
        await AssertUnchangedAsync(factory, vehicle.Id, expectedDriverId: null);
    }

    // The entry keeps the name as it was when written; a later rename shows only in later entries.
    [Fact]
    public async Task Audit_reference_keeps_the_driver_name_as_it_was()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var vehicle = await SeedVehicleAsync(factory, Plate);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        Assert.Equal(HttpStatusCode.OK, (await PutDriverAsync(client, vehicle.Id, Request(marko.Id, version: 1))).StatusCode);

        using (var rename = new HttpRequestMessage(HttpMethod.Put, $"/api/drivers/{marko.Id}")
        {
            Content = JsonContent.Create(new Dictionary<string, object?>
            {
                ["firstName"] = "Marko",
                ["lastName"] = "Marković",
                ["version"] = 1
            })
        })
        {
            rename.Headers.Add("X-CSRF-TOKEN", await GetTokenAsync(client));
            Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(rename)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, (await PutDriverAsync(client, vehicle.Id, Request(null, version: 2))).StatusCode);

        var changes = (await RecoveryTestData.AuditEntriesAsync(factory.Services))
            .Where(entry => entry.Operation == AuditOperations.VehicleDriverChanged)
            .OrderBy(entry => entry.Id)
            .Select(entry => Readable(entry.Changes))
            .ToList();
        Assert.Equal(
            [
                DriverChange(null, Reference(marko, "Petrović Marko")),
                DriverChange(Reference(marko, "Marković Marko"), null)
            ],
            changes);
    }

    [Fact]
    public async Task Exhausted_busy_retries_return_503_database_busy_and_commit_nothing()
    {
        await using var factory = await CreateFactoryAsync(busyTimeoutSeconds: 1);
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var vehicle = await SeedVehicleAsync(factory, Plate);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var token = await GetTokenAsync(client);

        HttpResponseMessage response;
        await using (var writeLock = await AcquireWriteLockAsync(factory.DatabasePath))
        {
            response = await PutDriverAsync(client, vehicle.Id, Request(marko.Id, version: 1), token);
            await ExecuteAsync(writeLock, "ROLLBACK;");
        }

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        await AssertApiErrorAsync(
            response,
            "DATABASE_BUSY",
            "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.");
        Assert.Contains(
            factory.LoggerProvider.Entries,
            entry => entry.Contains("VehicleDriverAssignmentTransaction exhausted its retry budget after 3 attempts", StringComparison.Ordinal));
        await AssertUnchangedAsync(factory, vehicle.Id, expectedDriverId: null);
    }

    // The audit insert fails only after the vehicle row already holds the new driver and version, so
    // the assignment has been written inside the same transaction and must be undone.
    [Fact]
    public async Task Failed_audit_write_after_the_driver_change_leaves_the_vehicle_unchanged()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var ana = await SeedDriverAsync(factory, "Ana", "Ilić");
        var vehicle = await SeedVehicleAsync(factory, Plate, currentDriverId: marko.Id);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        await InstallAuditFailureAfterDriverChangeAsync(factory.DatabasePath, ana.Id);

        var response = await PutDriverAsync(client, vehicle.Id, Request(ana.Id, version: 1));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        await AssertApiErrorAsync(response, "UNEXPECTED_ERROR", "Došlo je do neočekivane greške na serveru.");
        Assert.True(AuditFailureWasLogged(factory.LoggerProvider), "The injected audit failure did not fire.");
        await AssertUnchangedAsync(factory, vehicle.Id, expectedDriverId: marko.Id);
    }

    private static Dictionary<string, object?> Request(int? driverId, int version) => new()
    {
        ["driverId"] = driverId,
        ["version"] = version
    };

    // The stored text escapes letters such as ć; this keeps the order of the fields and shows them as letters.
    private static readonly JsonSerializerOptions ReadableJson = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static string Readable(string json)
    {
        using var document = JsonDocument.Parse(json);
        return JsonSerializer.Serialize(document.RootElement, ReadableJson);
    }

    /// <summary>The expected <c>Changes</c> of a <c>VehicleDriverChanged</c> entry.</summary>
    private static string DriverChange(string? old, string? @new) =>
        $"{{\"CurrentDriver\":{{\"Old\":{old ?? "null"},\"New\":{@new ?? "null"}}}}}";

    /// <summary>A driver reference as the audit writes it: the id and <c>Prezime Ime</c>.</summary>
    private static string Reference(Driver driver, string name) => $"{{\"Id\":{driver.Id},\"Name\":\"{name}\"}}";

    private static StringContent Json(string json) => new(json, System.Text.Encoding.UTF8, "application/json");

    private static void AssertCurrentDriver(JsonElement vehicle, int id, string firstName, string lastName)
    {
        var driver = vehicle.GetProperty("currentDriver");
        Assert.Equal(["id", "firstName", "lastName"], driver.EnumerateObject().Select(property => property.Name));
        Assert.Equal(id, driver.GetProperty("id").GetInt32());
        Assert.Equal(firstName, driver.GetProperty("firstName").GetString());
        Assert.Equal(lastName, driver.GetProperty("lastName").GetString());
    }

    /// <summary>The vehicle keeps its driver and version, and nothing was audited.</summary>
    private static async Task AssertUnchangedAsync(
        AuthenticationWebApplicationFactory factory,
        int vehicleId,
        int? expectedDriverId,
        int expectedVersion = 1)
    {
        Assert.Equal((expectedDriverId, expectedVersion), await StoredAssignmentAsync(factory, vehicleId));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    private static async Task<(int? DriverId, int Version)> StoredAssignmentAsync(AuthenticationWebApplicationFactory factory, int vehicleId)
    {
        var stored = (await VehiclesAsync(factory)).Single(vehicle => vehicle.Id == vehicleId);
        return (stored.CurrentDriverId, stored.Version);
    }

    private static async Task<List<Vehicle>> VehiclesAsync(AuthenticationWebApplicationFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Vehicles.AsNoTracking().ToListAsync();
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

    private static Task<HttpResponseMessage> PutDriverAsync(
        HttpClient client,
        int id,
        Dictionary<string, object?> body,
        string? token = null,
        bool includeToken = true) =>
        PutDriverAsync(client, id, JsonContent.Create(body), token, includeToken);

    private static async Task<HttpResponseMessage> PutDriverAsync(
        HttpClient client,
        int id,
        HttpContent content,
        string? token = null,
        bool includeToken = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/vehicles/{id}/driver") { Content = content };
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

    // Written directly, so the assignment is tested without the other endpoints.
    private static async Task<Driver> SeedDriverAsync(AuthenticationWebApplicationFactory factory, string firstName, string lastName)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var driver = new Driver { FirstName = firstName, LastName = lastName };
        dbContext.Drivers.Add(driver);
        await dbContext.SaveChangesAsync();
        return driver;
    }

    private static async Task<Vehicle> SeedVehicleAsync(
        AuthenticationWebApplicationFactory factory,
        string plate,
        int? currentDriverId = null,
        int version = 1)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var status = await dbContext.VehicleStatuses.SingleAsync(candidate => candidate.Code == VehicleStatusCodes.Available);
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

    private static async Task InstallAuditFailureAfterDriverChangeAsync(string databasePath, int newDriverId)
    {
        await using var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        await connection.OpenAsync();
        await ExecuteAsync(
            connection,
            "CREATE TRIGGER FailAuditAfterVehicleDriverChange BEFORE INSERT ON AuditEntries "
            + "WHEN NEW.EntityType = 'Vehicle' AND EXISTS (SELECT 1 FROM Vehicles "
            + "WHERE CAST(Vehicles.Id AS TEXT) = NEW.EntityId AND Vehicles.Version = 2 "
            + $"AND Vehicles.CurrentDriverId = {newDriverId}) "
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
