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

public sealed class VehicleStatusChangeTests
{
    private const string Password = "Privremena1!";
    private const string Username = "korisnik";

    private const string StatusMessage = "Izabrani status nije ispravan.";
    private const string VersionMessage = "Verzija vozila je obavezna.";
    private const string ConflictMessage = "Vozilo je u međuvremenu izmenjeno. Učitajte ponovo i ponovite izmenu.";

    private const string AuditFailureMessage = "Injected audit write failure after the vehicle status change.";

    private const string StoredPlate = "BG 253-KL";
    private const string StoredModel = "Daily";

    [Theory]
    [InlineData(UserRoles.Operator)]
    [InlineData(UserRoles.Administrator)]
    public async Task Operator_and_administrator_change_the_status_and_get_200_with_the_new_status_and_version(string role)
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, version: 4);
        using var client = await SignInNewUserAsync(factory, role);

        var response = await PutStatusAsync(client, vehicle.Id, Request(VehicleStatusCodes.InService, version: 4));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        using var body = await ReadJsonAsync(response);
        var updated = body.RootElement;
        Assert.Equal(vehicle.Id, updated.GetProperty("id").GetInt32());
        Assert.Equal(VehicleStatusCodes.InService, updated.GetProperty("status").GetString());
        Assert.Equal(5, updated.GetProperty("version").GetInt32());
        Assert.Equal(StoredPlate, updated.GetProperty("plate").GetString());

        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.Equal(VehicleStatusCodes.InService, stored.Status.Code);
        Assert.Equal(5, stored.Version);
        Assert.Equal(StoredPlate, stored.RegistrationPlate);
        Assert.Equal(StoredModel, stored.Model);
        Assert.True(stored.IsActive);

        var read = await client.GetAsync($"/api/vehicles/{vehicle.Id}");
        Assert.Equal(updated.GetRawText(), (await ReadJsonAsync(read)).RootElement.GetRawText());
    }

    [Fact]
    public async Task Viewer_gets_an_empty_403_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        var response = await PutStatusAsync(client, vehicle.Id, Request(VehicleStatusCodes.InService, version: 1));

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

        var response = await PutStatusAsync(client, vehicle.Id, Request(VehicleStatusCodes.InService, version: 1));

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

        var response = await PutStatusAsync(client, vehicle.Id, Request(VehicleStatusCodes.InService, version: 1));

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

        var missing = await PutStatusAsync(client, vehicle.Id, Request(VehicleStatusCodes.InService, version: 1), includeToken: false);
        var invalid = await PutStatusAsync(client, vehicle.Id, Request(VehicleStatusCodes.InService, version: 1), token: "invalid");

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await AssertNothingChangedAsync(factory);
    }

    // As the role of a role change (decided by the user on 2026-12-15): any letter case and
    // surrounding spaces are accepted, and the stored and returned value is the upper-case code.
    [Theory]
    [InlineData("in_service")]
    [InlineData("In_Service")]
    [InlineData("  IN_SERVICE ")]
    public async Task Status_in_any_letter_case_is_stored_as_the_upper_case_code(string status)
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutStatusAsync(client, vehicle.Id, Request(status, version: 1));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(VehicleStatusCodes.InService, body.RootElement.GetProperty("status").GetString());
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.Equal(VehicleStatusCodes.InService, stored.Status.Code);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        using var changes = JsonDocument.Parse(entry.Changes);
        Assert.Equal("IN_SERVICE", changes.RootElement.GetProperty("Status").GetProperty("New").GetString());
    }

    [Theory]
    [InlineData("""{"status":"PARKED","version":1}""")]
    [InlineData("""{"status":"1","version":1}""")]
    [InlineData("""{"status":"AVAILABLE,IN_SERVICE","version":1}""")]
    [InlineData("""{"status":"   ","version":1}""")]
    [InlineData("""{"status":"","version":1}""")]
    [InlineData("""{"status":null,"version":1}""")]
    [InlineData("""{"version":1}""")]
    public async Task An_invalid_status_is_a_field_error_with_the_agreed_message_and_nothing_changes(string json)
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutStatusAsync(client, vehicle.Id, Json(json));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = await ReadValidationErrorsAsync(response);
        Assert.Equal(["status"], errors.Keys);
        Assert.Equal([StatusMessage], errors["status"]);
        await AssertNothingChangedAsync(factory);
    }

    // A JSON number keeps the framework's generic JSON error, as on the role change (decided by
    // the user on 2026-12-15); it is still a 400 that changes nothing.
    [Fact]
    public async Task A_json_number_as_the_status_is_rejected_by_the_framework_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutStatusAsync(client, vehicle.Id, Json("""{"status":1,"version":1}"""));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = await ReadValidationErrorsAsync(response);
        Assert.Contains("$.status", errors.Keys);
        await AssertNothingChangedAsync(factory);
    }

    [Theory]
    [InlineData("""{"status":"IN_SERVICE"}""", false)]
    [InlineData("""{"status":"IN_SERVICE","version":null}""", false)]
    [InlineData("""{"status":"IN_SERVICE"}""", true)]
    public async Task Missing_version_is_a_field_error_not_a_conflict(string json, bool unknownVehicle)
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, version: 2);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutStatusAsync(client, unknownVehicle ? 999 : vehicle.Id, Json(json));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = await ReadValidationErrorsAsync(response);
        Assert.Equal(["version"], errors.Keys);
        Assert.Equal([VersionMessage], errors["version"]);
        await AssertNothingChangedAsync(factory, expectedVersion: 2);
    }

    [Fact]
    public async Task Missing_fields_are_reported_at_once_under_their_camel_case_keys()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutStatusAsync(client, vehicle.Id, Json("{}"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = await ReadValidationErrorsAsync(response);
        Assert.Equal(["status", "version"], errors.Keys);
        Assert.Equal([StatusMessage], errors["status"]);
        Assert.Equal([VersionMessage], errors["version"]);
        await AssertNothingChangedAsync(factory);
    }

    [Fact]
    public async Task Unknown_identifier_returns_vehicle_not_found_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedVehicleAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutStatusAsync(client, 999, Request(VehicleStatusCodes.InService, version: 1));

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

        var response = await PutStatusAsync(client, vehicle.Id, Request(VehicleStatusCodes.InService, sentVersion));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "VEHICLE_VERSION_CONFLICT", ConflictMessage);
        await AssertNothingChangedAsync(factory, expectedVersion: 3);
    }

    [Fact]
    public async Task Choosing_the_current_status_with_a_stale_version_returns_409_not_a_no_op()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, version: 2);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutStatusAsync(client, vehicle.Id, Request(VehicleStatusCodes.Available, version: 1));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertApiErrorAsync(response, "VEHICLE_VERSION_CONFLICT", ConflictMessage);
        await AssertNothingChangedAsync(factory, expectedVersion: 2);
    }

    // The comparison uses the normalized code, so the current status in another letter case is no change.
    [Theory]
    [InlineData("AVAILABLE")]
    [InlineData("available")]
    [InlineData(" Available ")]
    public async Task Choosing_the_current_status_returns_200_without_a_version_change_or_an_audit_entry(string status)
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, version: 3);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PutStatusAsync(client, vehicle.Id, Request(status, version: 3));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(VehicleStatusCodes.Available, body.RootElement.GetProperty("status").GetString());
        Assert.Equal(3, body.RootElement.GetProperty("version").GetInt32());
        await AssertNothingChangedAsync(factory, expectedVersion: 3);
    }

    [Fact]
    public async Task A_change_adds_exactly_one_audit_entry_with_the_old_and_new_codes()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, version: 2);
        await SeedUserAsync(factory, Username, [UserRoles.Operator]);
        var actor = await FindUserAsync(factory, Username);
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, Username);

        var response = await PutStatusAsync(client, vehicle.Id, Request(VehicleStatusCodes.InService, version: 2));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal(AuditOperations.VehicleStatusChanged, entry.Operation);
        Assert.Equal(AuditEntityTypes.Vehicle, entry.EntityType);
        Assert.Equal(vehicle.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), entry.EntityId);
        Assert.Equal(StoredPlate, entry.EntityKey);
        Assert.Equal(AuditActorTypes.SignedInUser, entry.ActorType);
        Assert.Equal(actor.Id, entry.ActorUserId);
        Assert.Equal(Username, entry.ActorName);
        Assert.Equal("""{"Status":{"Old":"AVAILABLE","New":"IN_SERVICE"}}""", entry.Changes);
    }

    [Fact]
    public async Task Every_status_can_be_reached_from_every_other_status()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, statusCode: VehicleStatusCodes.InService);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var steps = new[] { VehicleStatusCodes.OnTrip, VehicleStatusCodes.Available, VehicleStatusCodes.InService };

        var version = 1;
        foreach (var status in steps)
        {
            var response = await PutStatusAsync(client, vehicle.Id, Request(status, version));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            version++;
        }

        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.Equal(VehicleStatusCodes.InService, stored.Status.Code);
        Assert.Equal(4, stored.Version);
        var changes = (await RecoveryTestData.AuditEntriesAsync(factory.Services))
            .OrderBy(entry => entry.Id).Select(entry => entry.Changes).ToList();
        Assert.Equal(
            [
                """{"Status":{"Old":"IN_SERVICE","New":"ON_TRIP"}}""",
                """{"Status":{"Old":"ON_TRIP","New":"AVAILABLE"}}""",
                """{"Status":{"Old":"AVAILABLE","New":"IN_SERVICE"}}"""
            ],
            changes);
    }

    // An edit form loaded at version 1, then a status change: saving the form is refused.
    [Fact]
    public async Task An_edit_form_opened_before_the_status_change_gets_409_on_save()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var statusChange = await PutStatusAsync(client, vehicle.Id, Request(VehicleStatusCodes.OnTrip, version: 1));
        using var edit = new HttpRequestMessage(HttpMethod.Put, $"/api/vehicles/{vehicle.Id}")
        {
            Content = JsonContent.Create(new Dictionary<string, object?>
            {
                ["plate"] = StoredPlate,
                ["make"] = "Mercedes",
                ["model"] = StoredModel,
                ["startingMileage"] = 125000,
                ["version"] = 1
            })
        };
        edit.Headers.Add("X-CSRF-TOKEN", await GetTokenAsync(client));
        var editResponse = await client.SendAsync(edit);

        Assert.Equal(HttpStatusCode.OK, statusChange.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, editResponse.StatusCode);
        await AssertApiErrorAsync(editResponse, "VEHICLE_VERSION_CONFLICT", ConflictMessage);
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.Equal("Iveco", stored.Make);
        Assert.Equal(VehicleStatusCodes.OnTrip, stored.Status.Code);
        Assert.Equal(2, stored.Version);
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
            response = await PutStatusAsync(client, vehicle.Id, Request(VehicleStatusCodes.InService, version: 1), token);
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
            entry => entry.Contains("VehicleStatusChangeTransaction exhausted its retry budget after 3 attempts", StringComparison.Ordinal));
        await AssertNothingChangedAsync(factory);
    }

    // The audit insert fails only after the vehicle row already holds the new status and version,
    // so the status change has been written inside the same transaction and must be undone.
    [Fact]
    public async Task Failed_audit_write_after_the_status_change_leaves_the_vehicle_unchanged()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        await InstallAuditFailureAfterStatusChangeAsync(factory.DatabasePath);

        var response = await PutStatusAsync(client, vehicle.Id, Request(VehicleStatusCodes.InService, version: 1));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        await AssertApiErrorAsync(response, "UNEXPECTED_ERROR", "Došlo je do neočekivane greške na serveru.");
        Assert.True(AuditFailureWasLogged(factory.LoggerProvider), "The injected audit failure did not fire.");
        await AssertNothingChangedAsync(factory);
    }

    private static Dictionary<string, object?> Request(string status, int version) => new()
    {
        ["status"] = status,
        ["version"] = version
    };

    private static StringContent Json(string json) => new(json, System.Text.Encoding.UTF8, "application/json");

    /// <summary>The seeded vehicle keeps its status and version, and nothing was audited.</summary>
    private static async Task AssertNothingChangedAsync(AuthenticationWebApplicationFactory factory, int expectedVersion = 1)
    {
        var stored = Assert.Single(await VehiclesAsync(factory));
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

    private static Task<HttpResponseMessage> PutStatusAsync(
        HttpClient client,
        int id,
        Dictionary<string, object?> body,
        string? token = null,
        bool includeToken = true) =>
        PutStatusAsync(client, id, JsonContent.Create(body), token, includeToken);

    private static async Task<HttpResponseMessage> PutStatusAsync(
        HttpClient client,
        int id,
        HttpContent content,
        string? token = null,
        bool includeToken = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/vehicles/{id}/status") { Content = content };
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

    // Written directly, so the status change is tested without the create endpoint.
    private static async Task<Vehicle> SeedVehicleAsync(
        AuthenticationWebApplicationFactory factory,
        int version = 1,
        string statusCode = VehicleStatusCodes.Available)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var status = await dbContext.VehicleStatuses.SingleAsync(candidate => candidate.Code == statusCode);
        var vehicle = new Vehicle
        {
            RegistrationPlate = StoredPlate,
            Make = "Iveco",
            Model = StoredModel,
            StartingMileage = 125000,
            Status = status,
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

    private static async Task InstallAuditFailureAfterStatusChangeAsync(string databasePath)
    {
        await using var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        await connection.OpenAsync();
        await ExecuteAsync(
            connection,
            "CREATE TRIGGER FailAuditAfterVehicleStatusChange BEFORE INSERT ON AuditEntries "
            + "WHEN NEW.EntityType = 'Vehicle' AND EXISTS (SELECT 1 FROM Vehicles "
            + "JOIN VehicleStatuses ON VehicleStatuses.Id = Vehicles.StatusId "
            + "WHERE CAST(Vehicles.Id AS TEXT) = NEW.EntityId AND Vehicles.Version = 2 "
            + $"AND VehicleStatuses.Code = '{VehicleStatusCodes.InService}') "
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
