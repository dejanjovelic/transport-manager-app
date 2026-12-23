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

public sealed class VehicleReactivationTests
{
    private const string Password = "Privremena1!";
    private const string Username = "korisnik";

    private const string AlreadyActiveMessage = "Vozilo je već aktivno.";
    private const string ConflictMessage = "Vozilo je u međuvremenu izmenjeno. Učitajte ponovo i ponovite izmenu.";

    private const string AuditFailureMessage = "Injected audit write failure after the vehicle reactivation.";

    private const string Plate = "BG 253-KL";

    private static readonly DateTime DeactivatedAt = new(2026, 9, 15, 10, 0, 0, DateTimeKind.Utc);

    // The whole lifecycle through the API: a vehicle with a driver and a status other than
    // AVAILABLE is deactivated (which removes the driver) and then reactivated.
    [Fact]
    public async Task Administrator_reactivates_a_vehicle_and_gets_200_as_available_without_a_driver()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        var vehicle = await SeedVehicleAsync(
            factory, Plate, currentDriverId: marko.Id, version: 4, statusCode: VehicleStatusCodes.InService);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        Assert.Equal(HttpStatusCode.OK, (await PostDeactivateAsync(client, vehicle.Id, "Prodato")).StatusCode);

        var response = await PostReactivateAsync(client, vehicle.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        using var body = await ReadJsonAsync(response);
        var reply = body.RootElement;
        Assert.Equal(vehicle.Id, reply.GetProperty("id").GetInt32());
        Assert.True(reply.GetProperty("isActive").GetBoolean());
        Assert.Equal(JsonValueKind.Null, reply.GetProperty("deactivation").ValueKind);
        Assert.Equal(VehicleStatusCodes.Available, reply.GetProperty("status").GetString());
        // The driver removed by the deactivation is not restored.
        Assert.Equal(JsonValueKind.Null, reply.GetProperty("currentDriver").ValueKind);
        // 4 seeded, 5 after the deactivation, 6 after the reactivation.
        Assert.Equal(6, reply.GetProperty("version").GetInt32());
        Assert.Equal(Plate, reply.GetProperty("plate").GetString());

        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.True(stored.IsActive);
        Assert.Null(stored.DeactivationReason);
        Assert.Null(stored.DeactivatedAtUtc);
        Assert.Null(stored.DeactivatedByUserId);
        Assert.Null(stored.DeactivatedByName);
        Assert.Equal(VehicleStatusCodes.Available, stored.Status.Code);
        Assert.Null(stored.CurrentDriverId);
        Assert.Equal(6, stored.Version);
        Assert.Equal("Iveco", stored.Make);

        var driver = Assert.Single(await DriversAsync(factory));
        Assert.True(driver.IsActive);
        Assert.Equal(1, driver.Version);

        var read = await client.GetAsync($"/api/vehicles/{vehicle.Id}");
        Assert.Equal(reply.GetRawText(), (await ReadJsonAsync(read)).RootElement.GetRawText());
    }

    [Fact]
    public async Task Reactivating_a_vehicle_whose_status_changes_adds_one_entry_with_the_status_and_keeps_the_deactivation_entry()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedVehicleAsync(factory, Plate, version: 2, statusCode: VehicleStatusCodes.OnTrip);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        var administrator = await FindUserAsync(factory, Username);
        Assert.Equal(HttpStatusCode.OK, (await PostDeactivateAsync(client, vehicle.Id, "Prodato")).StatusCode);
        var deactivationEntry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));

        var before = DateTime.UtcNow;
        var response = await PostReactivateAsync(client, vehicle.Id);
        var after = DateTime.UtcNow;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entries = await RecoveryTestData.AuditEntriesAsync(factory.Services);
        Assert.Equal(2, entries.Count);
        // The earlier deactivation entry is unchanged.
        var keptEntry = entries.Single(entry => entry.Id == deactivationEntry.Id);
        Assert.Equal(AuditOperations.VehicleDeactivated, keptEntry.Operation);
        Assert.Equal(deactivationEntry.Changes, keptEntry.Changes);
        Assert.Equal(deactivationEntry.OccurredAtUtc, keptEntry.OccurredAtUtc);

        var entry = entries.Single(candidate => candidate.Id != deactivationEntry.Id);
        Assert.Equal(AuditOperations.VehicleReactivated, entry.Operation);
        Assert.Equal(AuditEntityTypes.Vehicle, entry.EntityType);
        Assert.Equal(vehicle.Id.ToString(CultureInfo.InvariantCulture), entry.EntityId);
        Assert.Equal(Plate, entry.EntityKey);
        Assert.Equal(AuditActorTypes.SignedInUser, entry.ActorType);
        Assert.Equal(administrator.Id, entry.ActorUserId);
        Assert.Equal(Username, entry.ActorName);
        Assert.InRange(DateTime.SpecifyKind(entry.OccurredAtUtc, DateTimeKind.Utc), before, after);
        Assert.Equal(
            """{"IsActive":{"Old":false,"New":true},"DeactivationReason":{"Old":"Prodato","New":null},"Status":{"Old":"ON_TRIP","New":"AVAILABLE"}}""",
            entry.Changes);
    }

    [Fact]
    public async Task Reactivating_a_vehicle_that_is_already_available_records_no_status_change()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedInactiveVehicleAsync(factory, Plate, version: 3);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        var response = await PostReactivateAsync(client, vehicle.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(4, body.RootElement.GetProperty("version").GetInt32());
        Assert.Equal(VehicleStatusCodes.Available, body.RootElement.GetProperty("status").GetString());
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal(AuditOperations.VehicleReactivated, entry.Operation);
        Assert.Equal(
            """{"IsActive":{"Old":false,"New":true},"DeactivationReason":{"Old":"Prodato","New":null}}""",
            entry.Changes);
    }

    [Theory]
    [InlineData(UserRoles.Operator)]
    [InlineData(UserRoles.Viewer)]
    public async Task Operator_and_viewer_get_an_empty_403_and_nothing_changes(string role)
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedInactiveVehicleAsync(factory, Plate, version: 3, statusCode: VehicleStatusCodes.InService);
        using var client = await SignInNewUserAsync(factory, role);

        var response = await PostReactivateAsync(client, vehicle.Id);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        AssertNoStore(response);
        await AssertInactiveVehicleUnchangedAsync(factory);
    }

    [Fact]
    public async Task Restricted_session_gets_an_empty_403_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedInactiveVehicleAsync(factory, Plate, version: 3, statusCode: VehicleStatusCodes.InService);
        await SeedUserAsync(factory, "privremeni", [UserRoles.Administrator], mustChangePassword: true);
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, "privremeni");

        var response = await PostReactivateAsync(client, vehicle.Id);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        await AssertInactiveVehicleUnchangedAsync(factory);
    }

    [Fact]
    public async Task Anonymous_request_gets_an_empty_401_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedInactiveVehicleAsync(factory, Plate, version: 3, statusCode: VehicleStatusCodes.InService);
        using var client = factory.CreateHttpsClient();

        var response = await PostReactivateAsync(client, vehicle.Id);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        await AssertInactiveVehicleUnchangedAsync(factory);
    }

    [Fact]
    public async Task Missing_or_invalid_antiforgery_token_returns_400_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedInactiveVehicleAsync(factory, Plate, version: 3, statusCode: VehicleStatusCodes.InService);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        var missing = await PostReactivateAsync(client, vehicle.Id, includeToken: false);
        var invalid = await PostReactivateAsync(client, vehicle.Id, token: "invalid");

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await AssertInactiveVehicleUnchangedAsync(factory);
    }

    [Fact]
    public async Task Unknown_identifier_returns_vehicle_not_found_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedInactiveVehicleAsync(factory, Plate, version: 3, statusCode: VehicleStatusCodes.InService);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        var response = await PostReactivateAsync(client, 999);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "VEHICLE_NOT_FOUND", "Vozilo nije pronađeno.");
        await AssertInactiveVehicleUnchangedAsync(factory);
    }

    [Fact]
    public async Task Active_vehicle_returns_vehicle_already_active_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, "Marko", "Petrović");
        // A status other than AVAILABLE and a driver, so a wrong reset of either shows.
        var vehicle = await SeedVehicleAsync(
            factory, Plate, currentDriverId: marko.Id, version: 3, statusCode: VehicleStatusCodes.InService);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        var response = await PostReactivateAsync(client, vehicle.Id);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "VEHICLE_ALREADY_ACTIVE", AlreadyActiveMessage);
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.True(stored.IsActive);
        Assert.Equal(VehicleStatusCodes.InService, stored.Status.Code);
        Assert.Equal(marko.Id, stored.CurrentDriverId);
        Assert.Equal(3, stored.Version);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    // Both requests reach the barrier before either transaction begins; the write lock then
    // serializes them, and the second reads the first one's reactivation.
    [Fact]
    public async Task Of_two_concurrent_reactivations_one_succeeds_and_the_other_gets_vehicle_already_active()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedInactiveVehicleAsync(factory, Plate, version: 3, statusCode: VehicleStatusCodes.InService);
        using var firstClient = await SignInNewUserAsync(factory, UserRoles.Administrator);
        await SeedUserAsync(factory, "drugi", [UserRoles.Administrator], "Drugi", "Administrator");
        using var secondClient = factory.CreateHttpsClient();
        await SignInAsync(secondClient, "drugi");
        var firstToken = await GetTokenAsync(firstClient);
        var secondToken = await GetTokenAsync(secondClient);

        factory.TransactionBarrier.Arm(participantCount: 2);
        var responses = await Task.WhenAll(
            PostReactivateAsync(firstClient, vehicle.Id, firstToken),
            PostReactivateAsync(secondClient, vehicle.Id, secondToken));

        Assert.True(factory.TransactionBarrier.Released);
        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.BadRequest],
            responses.Select(response => response.StatusCode).Order());
        var winnerIndex = responses[0].StatusCode == HttpStatusCode.OK ? 0 : 1;
        await AssertApiErrorAsync(responses[1 - winnerIndex], "VEHICLE_ALREADY_ACTIVE", AlreadyActiveMessage);
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.True(stored.IsActive);
        Assert.Equal(VehicleStatusCodes.Available, stored.Status.Code);
        Assert.Equal(4, stored.Version);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal(AuditOperations.VehicleReactivated, entry.Operation);
    }

    public static TheoryData<string> VersionedActions => new() { "edit", "status", "driver" };

    // The reactivation raised the version from 3 to 4; an operator then changes the vehicle again.
    [Theory]
    [MemberData(nameof(VersionedActions))]
    public async Task A_change_of_the_reactivated_vehicle_with_its_new_version_succeeds(string action)
    {
        await using var factory = await CreateFactoryAsync();
        var ana = await SeedDriverAsync(factory, "Ana", "Ilić");
        var vehicle = await SeedInactiveVehicleAsync(factory, Plate, version: 3);
        using var operatorClient = await SignInNewUserAsync(factory, UserRoles.Operator);
        using var administratorClient = await SignInAdministratorAsync(factory);
        Assert.Equal(HttpStatusCode.OK, (await PostReactivateAsync(administratorClient, vehicle.Id)).StatusCode);

        var response = await SendVersionedActionAsync(operatorClient, action, vehicle.Id, version: 4, driverId: ana.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(5, body.RootElement.GetProperty("version").GetInt32());
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.True(stored.IsActive);
        Assert.Equal(5, stored.Version);
        switch (action)
        {
            case "edit":
                Assert.Equal("Mercedes", stored.Make);
                break;
            case "status":
                Assert.Equal(VehicleStatusCodes.InService, stored.Status.Code);
                break;
            default:
                Assert.Equal(ana.Id, stored.CurrentDriverId);
                break;
        }
    }

    // A dialog opened at version 3 (before the reactivation) saves after it raised the version to 4.
    [Theory]
    [MemberData(nameof(VersionedActions))]
    public async Task A_dialog_opened_before_the_reactivation_gets_409_on_save(string action)
    {
        await using var factory = await CreateFactoryAsync();
        var ana = await SeedDriverAsync(factory, "Ana", "Ilić");
        var vehicle = await SeedInactiveVehicleAsync(factory, Plate, version: 3);
        using var operatorClient = await SignInNewUserAsync(factory, UserRoles.Operator);
        using var administratorClient = await SignInAdministratorAsync(factory);
        Assert.Equal(HttpStatusCode.OK, (await PostReactivateAsync(administratorClient, vehicle.Id)).StatusCode);

        var response = await SendVersionedActionAsync(operatorClient, action, vehicle.Id, version: 3, driverId: ana.Id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertApiErrorAsync(response, "VEHICLE_VERSION_CONFLICT", ConflictMessage);
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.True(stored.IsActive);
        Assert.Equal("Iveco", stored.Make);
        Assert.Equal(VehicleStatusCodes.Available, stored.Status.Code);
        Assert.Null(stored.CurrentDriverId);
        Assert.Equal(4, stored.Version);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal(AuditOperations.VehicleReactivated, entry.Operation);
    }

    [Fact]
    public async Task Exhausted_busy_retries_return_503_database_busy_and_commit_nothing()
    {
        await using var factory = await CreateFactoryAsync(busyTimeoutSeconds: 1);
        var vehicle = await SeedInactiveVehicleAsync(factory, Plate, version: 3, statusCode: VehicleStatusCodes.InService);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        var token = await GetTokenAsync(client);

        HttpResponseMessage response;
        await using (var writeLock = await AcquireWriteLockAsync(factory.DatabasePath))
        {
            response = await PostReactivateAsync(client, vehicle.Id, token);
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
            entry => entry.Contains("VehicleReactivationTransaction exhausted its retry budget after 3 attempts", StringComparison.Ordinal));
        await AssertInactiveVehicleUnchangedAsync(factory);
    }

    // The audit insert fails only after the vehicle row is already active and AVAILABLE, so the
    // reactivation has been written inside the same transaction and must be undone.
    [Fact]
    public async Task Failed_audit_write_after_the_reactivation_leaves_the_vehicle_inactive_with_its_deactivation()
    {
        await using var factory = await CreateFactoryAsync();
        var vehicle = await SeedInactiveVehicleAsync(factory, Plate, version: 3, statusCode: VehicleStatusCodes.InService);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        await InstallAuditFailureAfterReactivationAsync(factory.DatabasePath);

        var response = await PostReactivateAsync(client, vehicle.Id);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        await AssertApiErrorAsync(response, "UNEXPECTED_ERROR", "Došlo je do neočekivane greške na serveru.");
        Assert.True(AuditFailureWasLogged(factory.LoggerProvider), "The injected audit failure did not fire.");
        await AssertInactiveVehicleUnchangedAsync(factory);
    }

    private static Task<HttpResponseMessage> SendVersionedActionAsync(
        HttpClient client,
        string action,
        int id,
        int version,
        int driverId) =>
        action switch
        {
            "edit" => SendAsync(
                client,
                HttpMethod.Put,
                $"/api/vehicles/{id}",
                new Dictionary<string, object?>
                {
                    ["plate"] = Plate,
                    ["make"] = "Mercedes",
                    ["model"] = "Daily",
                    ["startingMileage"] = 125000,
                    ["version"] = version
                }),
            "status" => SendAsync(
                client, HttpMethod.Put, $"/api/vehicles/{id}/status", new { status = VehicleStatusCodes.InService, version }),
            "driver" => SendAsync(client, HttpMethod.Put, $"/api/vehicles/{id}/driver", new { driverId, version }),
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, null)
        };

    /// <summary>The vehicle seeded by <see cref="SeedInactiveVehicleAsync"/> as IN_SERVICE at version 3 kept every value, and nothing was audited.</summary>
    private static async Task AssertInactiveVehicleUnchangedAsync(AuthenticationWebApplicationFactory factory)
    {
        var stored = Assert.Single(await VehiclesAsync(factory));
        Assert.False(stored.IsActive);
        Assert.Equal("Prodato", stored.DeactivationReason);
        Assert.Equal(DeactivatedAt, DateTime.SpecifyKind(stored.DeactivatedAtUtc!.Value, DateTimeKind.Utc));
        Assert.Equal("earlier-administrator", stored.DeactivatedByUserId);
        Assert.Equal("Ana Anić", stored.DeactivatedByName);
        Assert.Equal(VehicleStatusCodes.InService, stored.Status.Code);
        Assert.Null(stored.CurrentDriverId);
        Assert.Equal(3, stored.Version);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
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

    private static async Task<HttpResponseMessage> PostReactivateAsync(
        HttpClient client,
        int id,
        string? token = null,
        bool includeToken = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/vehicles/{id}/reactivate");
        if (includeToken)
        {
            request.Headers.Add("X-CSRF-TOKEN", token ?? await GetTokenAsync(client));
        }

        return await client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> PostDeactivateAsync(HttpClient client, int id, string reason) =>
        SendAsync(client, HttpMethod.Post, $"/api/vehicles/{id}/deactivate", new { reason });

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

    // Written directly, so the reactivation is tested without the create endpoint.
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

    /// <summary>An inactive vehicle without a driver, with a stored deactivation and no audit entry.</summary>
    private static async Task<Vehicle> SeedInactiveVehicleAsync(
        AuthenticationWebApplicationFactory factory,
        string plate,
        int version,
        string statusCode = VehicleStatusCodes.Available)
    {
        var vehicle = await SeedVehicleAsync(factory, plate, version: version, statusCode: statusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await dbContext.Vehicles.SingleAsync(candidate => candidate.Id == vehicle.Id);
        stored.IsActive = false;
        stored.DeactivationReason = "Prodato";
        stored.DeactivatedAtUtc = DeactivatedAt;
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

    private static async Task<HttpClient> SignInAdministratorAsync(AuthenticationWebApplicationFactory factory)
    {
        await SeedUserAsync(factory, "admin", [UserRoles.Administrator]);
        var client = factory.CreateHttpsClient();
        await SignInAsync(client, "admin");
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

    // Fires only when the vehicle row is already active, AVAILABLE, without stored deactivation
    // data, at version 4.
    private static async Task InstallAuditFailureAfterReactivationAsync(string databasePath)
    {
        await using var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        await connection.OpenAsync();
        await ExecuteAsync(
            connection,
            "CREATE TRIGGER FailAuditAfterVehicleReactivation BEFORE INSERT ON AuditEntries "
            + $"WHEN NEW.Operation = '{AuditOperations.VehicleReactivated}' AND EXISTS (SELECT 1 FROM Vehicles "
            + "JOIN VehicleStatuses ON VehicleStatuses.Id = Vehicles.StatusId "
            + "WHERE CAST(Vehicles.Id AS TEXT) = NEW.EntityId AND Vehicles.IsActive = 1 "
            + $"AND VehicleStatuses.Code = '{VehicleStatusCodes.Available}' "
            + "AND Vehicles.DeactivationReason IS NULL AND Vehicles.DeactivatedAtUtc IS NULL "
            + "AND Vehicles.DeactivatedByUserId IS NULL AND Vehicles.DeactivatedByName IS NULL "
            + "AND Vehicles.Version = 4) "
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
