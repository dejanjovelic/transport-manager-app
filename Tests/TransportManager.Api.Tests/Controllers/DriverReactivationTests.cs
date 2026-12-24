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

public sealed class DriverReactivationTests
{
    private const string Password = "Privremena1!";
    private const string Username = "korisnik";

    private const string AlreadyActiveMessage = "Vozač je već aktivan.";
    private const string ConflictMessage = "Vozač je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.";

    private const string AuditFailureMessage = "Injected audit write failure after the driver reactivation.";

    private const string Plate = "BG 253-KL";

    private static readonly DateTime DeactivatedAt = new(2026, 9, 15, 10, 0, 0, DateTimeKind.Utc);

    // The whole lifecycle through the API: a driver on a vehicle is deactivated (which takes them
    // off it) and then reactivated.
    [Fact]
    public async Task Administrator_reactivates_a_driver_and_gets_200_as_active_without_a_vehicle()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, version: 4);
        await SeedVehicleAsync(factory, Plate, currentDriverId: marko.Id);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        Assert.Equal(HttpStatusCode.OK, (await PostDeactivateAsync(client, marko.Id, "Otkaz")).StatusCode);

        var response = await PostReactivateAsync(client, marko.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        using var body = await ReadJsonAsync(response);
        var reply = body.RootElement;
        Assert.Equal(marko.Id, reply.GetProperty("id").GetInt32());
        Assert.Equal("Marko", reply.GetProperty("firstName").GetString());
        Assert.Equal("Petrović", reply.GetProperty("lastName").GetString());
        Assert.True(reply.GetProperty("isActive").GetBoolean());
        Assert.Equal(JsonValueKind.Null, reply.GetProperty("deactivation").ValueKind);
        // The vehicle removed by the deactivation is not restored.
        Assert.Equal(JsonValueKind.Null, reply.GetProperty("currentVehicle").ValueKind);
        // 4 seeded, 5 after the deactivation, 6 after the reactivation.
        Assert.Equal(6, reply.GetProperty("version").GetInt32());

        var stored = Assert.Single(await DriversAsync(factory));
        Assert.True(stored.IsActive);
        Assert.Null(stored.DeactivationReason);
        Assert.Null(stored.DeactivatedAtUtc);
        Assert.Null(stored.DeactivatedByUserId);
        Assert.Null(stored.DeactivatedByName);
        Assert.Equal(6, stored.Version);
        Assert.Equal("064 123 4567", stored.PhoneNumber);
        Assert.Equal("Vikendom ne radi", stored.Note);

        // Only the deactivation raised the vehicle's version.
        var vehicle = Assert.Single(await VehiclesAsync(factory));
        Assert.Null(vehicle.CurrentDriverId);
        Assert.Equal(2, vehicle.Version);

        var read = await client.GetAsync($"/api/drivers/{marko.Id}");
        Assert.Equal(reply.GetRawText(), (await ReadJsonAsync(read)).RootElement.GetRawText());
    }

    [Fact]
    public async Task Reactivation_adds_one_audit_entry_and_keeps_the_deactivation_entry()
    {
        await using var factory = await CreateFactoryAsync();
        var marko = await SeedDriverAsync(factory, version: 2);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        var administrator = await FindUserAsync(factory, Username);
        Assert.Equal(HttpStatusCode.OK, (await PostDeactivateAsync(client, marko.Id, "Otkaz")).StatusCode);
        var deactivationEntry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));

        var before = DateTime.UtcNow;
        var response = await PostReactivateAsync(client, marko.Id);
        var after = DateTime.UtcNow;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entries = await RecoveryTestData.AuditEntriesAsync(factory.Services);
        Assert.Equal(2, entries.Count);
        var keptEntry = entries.Single(entry => entry.Id == deactivationEntry.Id);
        Assert.Equal(AuditOperations.DriverDeactivated, keptEntry.Operation);
        Assert.Equal(deactivationEntry.Changes, keptEntry.Changes);
        Assert.Equal(deactivationEntry.OccurredAtUtc, keptEntry.OccurredAtUtc);

        var entry = entries.Single(candidate => candidate.Id != deactivationEntry.Id);
        Assert.Equal(AuditOperations.DriverReactivated, entry.Operation);
        Assert.Equal(AuditEntityTypes.Driver, entry.EntityType);
        Assert.Equal(marko.Id.ToString(CultureInfo.InvariantCulture), entry.EntityId);
        Assert.Equal("Petrović Marko", entry.EntityKey);
        Assert.Equal(AuditActorTypes.SignedInUser, entry.ActorType);
        Assert.Equal(administrator.Id, entry.ActorUserId);
        Assert.Equal(Username, entry.ActorName);
        Assert.InRange(DateTime.SpecifyKind(entry.OccurredAtUtc, DateTimeKind.Utc), before, after);
        Assert.Equal(
            """{"IsActive":{"Old":false,"New":true},"DeactivationReason":{"Old":"Otkaz","New":null}}""",
            entry.Changes);
    }

    [Theory]
    [InlineData(UserRoles.Operator)]
    [InlineData(UserRoles.Viewer)]
    public async Task Operator_and_viewer_get_an_empty_403_and_nothing_changes(string role)
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedInactiveDriverAsync(factory);
        using var client = await SignInNewUserAsync(factory, role);

        var response = await PostReactivateAsync(client, driver.Id);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        AssertNoStore(response);
        await AssertInactiveDriverUnchangedAsync(factory);
    }

    [Fact]
    public async Task Restricted_session_gets_an_empty_403_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedInactiveDriverAsync(factory);
        await SeedUserAsync(factory, "privremeni", [UserRoles.Administrator], mustChangePassword: true);
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, "privremeni");

        var response = await PostReactivateAsync(client, driver.Id);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        await AssertInactiveDriverUnchangedAsync(factory);
    }

    [Fact]
    public async Task Anonymous_request_gets_an_empty_401_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedInactiveDriverAsync(factory);
        using var client = factory.CreateHttpsClient();

        var response = await PostReactivateAsync(client, driver.Id);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        await AssertInactiveDriverUnchangedAsync(factory);
    }

    [Fact]
    public async Task Missing_or_invalid_antiforgery_token_returns_400_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedInactiveDriverAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        var missing = await PostReactivateAsync(client, driver.Id, includeToken: false);
        var invalid = await PostReactivateAsync(client, driver.Id, token: "invalid");

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await AssertInactiveDriverUnchangedAsync(factory);
    }

    [Fact]
    public async Task Unknown_identifier_returns_driver_not_found_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedInactiveDriverAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        var response = await PostReactivateAsync(client, 999);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "DRIVER_NOT_FOUND", "Vozač nije pronađen.");
        await AssertInactiveDriverUnchangedAsync(factory);
    }

    [Fact]
    public async Task Active_driver_returns_driver_already_active_and_nothing_changes()
    {
        await using var factory = await CreateFactoryAsync();
        // On a vehicle, so a wrong removal shows.
        var marko = await SeedDriverAsync(factory, version: 3);
        await SeedVehicleAsync(factory, Plate, currentDriverId: marko.Id);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        var response = await PostReactivateAsync(client, marko.Id);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "DRIVER_ALREADY_ACTIVE", AlreadyActiveMessage);
        var stored = Assert.Single(await DriversAsync(factory));
        Assert.True(stored.IsActive);
        Assert.Equal(3, stored.Version);
        var vehicle = Assert.Single(await VehiclesAsync(factory));
        Assert.Equal(marko.Id, vehicle.CurrentDriverId);
        Assert.Equal(1, vehicle.Version);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    // Both requests reach the barrier before either transaction begins; the write lock then
    // serializes them, and the second reads the first one's reactivation.
    [Fact]
    public async Task Of_two_concurrent_reactivations_one_succeeds_and_the_other_gets_driver_already_active()
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedInactiveDriverAsync(factory);
        using var firstClient = await SignInNewUserAsync(factory, UserRoles.Administrator);
        await SeedUserAsync(factory, "drugi", [UserRoles.Administrator], "Drugi", "Administrator");
        using var secondClient = factory.CreateHttpsClient();
        await SignInAsync(secondClient, "drugi");
        var firstToken = await GetTokenAsync(firstClient);
        var secondToken = await GetTokenAsync(secondClient);

        factory.TransactionBarrier.Arm(participantCount: 2);
        var responses = await Task.WhenAll(
            PostReactivateAsync(firstClient, driver.Id, firstToken),
            PostReactivateAsync(secondClient, driver.Id, secondToken));

        Assert.True(factory.TransactionBarrier.Released);
        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.BadRequest],
            responses.Select(response => response.StatusCode).Order());
        var winnerIndex = responses[0].StatusCode == HttpStatusCode.OK ? 0 : 1;
        await AssertApiErrorAsync(responses[1 - winnerIndex], "DRIVER_ALREADY_ACTIVE", AlreadyActiveMessage);
        var stored = Assert.Single(await DriversAsync(factory));
        Assert.True(stored.IsActive);
        Assert.Equal(4, stored.Version);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal(AuditOperations.DriverReactivated, entry.Operation);
    }

    [Fact]
    public async Task A_reactivated_driver_is_assignable_again_and_can_be_assigned_to_a_vehicle()
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedInactiveDriverAsync(factory);
        var vehicle = await SeedVehicleAsync(factory, Plate);
        using var operatorClient = await SignInNewUserAsync(factory, UserRoles.Operator);
        using var administratorClient = await SignInAdministratorAsync(factory);
        Assert.Empty(await AssignableIdsAsync(operatorClient));

        Assert.Equal(HttpStatusCode.OK, (await PostReactivateAsync(administratorClient, driver.Id)).StatusCode);

        Assert.Equal([driver.Id], await AssignableIdsAsync(operatorClient));
        var response = await SendAsync(
            operatorClient, HttpMethod.Put, $"/api/vehicles/{vehicle.Id}/driver", new { driverId = driver.Id, version = 1 });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(driver.Id, Assert.Single(await VehiclesAsync(factory)).CurrentDriverId);
    }

    // The reactivation raised the version from 3 to 4; an operator then edits the driver.
    [Fact]
    public async Task Editing_the_reactivated_driver_with_the_new_version_succeeds()
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedInactiveDriverAsync(factory);
        using var operatorClient = await SignInNewUserAsync(factory, UserRoles.Operator);
        using var administratorClient = await SignInAdministratorAsync(factory);
        Assert.Equal(HttpStatusCode.OK, (await PostReactivateAsync(administratorClient, driver.Id)).StatusCode);

        var response = await PutDriverAsync(operatorClient, driver.Id, version: 4);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stored = Assert.Single(await DriversAsync(factory));
        Assert.True(stored.IsActive);
        Assert.Equal("Milan", stored.FirstName);
        Assert.Equal(5, stored.Version);
    }

    // A form opened at version 3 (before the reactivation) saves after it raised the version to 4.
    [Fact]
    public async Task An_edit_form_opened_before_the_reactivation_gets_409_on_save()
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedInactiveDriverAsync(factory);
        using var operatorClient = await SignInNewUserAsync(factory, UserRoles.Operator);
        using var administratorClient = await SignInAdministratorAsync(factory);
        Assert.Equal(HttpStatusCode.OK, (await PostReactivateAsync(administratorClient, driver.Id)).StatusCode);

        var response = await PutDriverAsync(operatorClient, driver.Id, version: 3);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertApiErrorAsync(response, "DRIVER_VERSION_CONFLICT", ConflictMessage);
        var stored = Assert.Single(await DriversAsync(factory));
        Assert.True(stored.IsActive);
        Assert.Equal("Marko", stored.FirstName);
        Assert.Equal(4, stored.Version);
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal(AuditOperations.DriverReactivated, entry.Operation);
    }

    [Fact]
    public async Task Exhausted_busy_retries_return_503_database_busy_and_commit_nothing()
    {
        await using var factory = await CreateFactoryAsync(busyTimeoutSeconds: 1);
        var driver = await SeedInactiveDriverAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        var token = await GetTokenAsync(client);

        HttpResponseMessage response;
        await using (var writeLock = await AcquireWriteLockAsync(factory.DatabasePath))
        {
            response = await PostReactivateAsync(client, driver.Id, token);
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
            entry => entry.Contains("DriverReactivationTransaction exhausted its retry budget after 3 attempts", StringComparison.Ordinal));
        await AssertInactiveDriverUnchangedAsync(factory);
    }

    // The audit insert fails only after the driver row is already active, so the
    // reactivation has been written inside the same transaction and must be undone.
    [Fact]
    public async Task Failed_audit_write_after_the_reactivation_leaves_the_driver_inactive_with_their_deactivation()
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedInactiveDriverAsync(factory);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        await InstallAuditFailureAfterReactivationAsync(factory.DatabasePath);

        var response = await PostReactivateAsync(client, driver.Id);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        await AssertApiErrorAsync(response, "UNEXPECTED_ERROR", "Došlo je do neočekivane greške na serveru.");
        Assert.True(AuditFailureWasLogged(factory.LoggerProvider), "The injected audit failure did not fire.");
        await AssertInactiveDriverUnchangedAsync(factory);
    }

    /// <summary>The driver seeded by <see cref="SeedInactiveDriverAsync"/> kept every value, and nothing was audited.</summary>
    private static async Task AssertInactiveDriverUnchangedAsync(AuthenticationWebApplicationFactory factory)
    {
        var stored = Assert.Single(await DriversAsync(factory));
        Assert.False(stored.IsActive);
        Assert.Equal("Otkaz", stored.DeactivationReason);
        Assert.Equal(DeactivatedAt, DateTime.SpecifyKind(stored.DeactivatedAtUtc!.Value, DateTimeKind.Utc));
        Assert.Equal("earlier-administrator", stored.DeactivatedByUserId);
        Assert.Equal("Ana Anić", stored.DeactivatedByName);
        Assert.Equal(3, stored.Version);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    private static async Task<List<Driver>> DriversAsync(AuthenticationWebApplicationFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Drivers.AsNoTracking().ToListAsync();
    }

    private static async Task<List<Vehicle>> VehiclesAsync(AuthenticationWebApplicationFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Vehicles.AsNoTracking().ToListAsync();
    }

    private static async Task<int[]> AssignableIdsAsync(HttpClient client)
    {
        using var body = await ReadJsonAsync(await client.GetAsync("/api/drivers/assignable"));
        return body.RootElement.EnumerateArray().Select(driver => driver.GetProperty("id").GetInt32()).ToArray();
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
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/drivers/{id}/reactivate");
        if (includeToken)
        {
            request.Headers.Add("X-CSRF-TOKEN", token ?? await GetTokenAsync(client));
        }

        return await client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> PostDeactivateAsync(HttpClient client, int id, string reason) =>
        SendAsync(client, HttpMethod.Post, $"/api/drivers/{id}/deactivate", new { reason });

    private static Task<HttpResponseMessage> PutDriverAsync(HttpClient client, int id, int version) =>
        SendAsync(client, HttpMethod.Put, $"/api/drivers/{id}", new { firstName = "Milan", lastName = "Petrović", version });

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

    private static Task<Driver> SeedDriverAsync(AuthenticationWebApplicationFactory factory, int version) =>
        AddDriverAsync(factory, new Driver
        {
            FirstName = "Marko",
            LastName = "Petrović",
            PhoneNumber = "064 123 4567",
            Note = "Vikendom ne radi",
            Version = version
        });

    /// <summary>An inactive driver at version 3, with a stored deactivation and no audit entry.</summary>
    private static Task<Driver> SeedInactiveDriverAsync(AuthenticationWebApplicationFactory factory) =>
        AddDriverAsync(factory, new Driver
        {
            FirstName = "Marko",
            LastName = "Petrović",
            IsActive = false,
            DeactivationReason = "Otkaz",
            DeactivatedAtUtc = DeactivatedAt,
            DeactivatedByUserId = "earlier-administrator",
            DeactivatedByName = "Ana Anić",
            Version = 3
        });

    private static async Task<Driver> AddDriverAsync(AuthenticationWebApplicationFactory factory, Driver driver)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        dbContext.Drivers.Add(driver);
        await dbContext.SaveChangesAsync();
        return driver;
    }

    // Written directly, so the reactivation is tested without the create endpoint.
    private static async Task<Vehicle> SeedVehicleAsync(
        AuthenticationWebApplicationFactory factory,
        string plate,
        int? currentDriverId = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var status = await dbContext.VehicleStatuses.SingleAsync(
            candidate => candidate.Code == VehicleStatusCodes.Available);
        var vehicle = new Vehicle
        {
            RegistrationPlate = plate,
            Make = "Iveco",
            Model = "Daily",
            StartingMileage = 125000,
            Status = status,
            CurrentDriverId = currentDriverId,
            IsActive = true,
            Version = 1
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

    // Fires only when the driver row is already active, without stored deactivation data, at version 4.
    private static async Task InstallAuditFailureAfterReactivationAsync(string databasePath)
    {
        await using var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        await connection.OpenAsync();
        await ExecuteAsync(
            connection,
            "CREATE TRIGGER FailAuditAfterDriverReactivation BEFORE INSERT ON AuditEntries "
            + $"WHEN NEW.Operation = '{AuditOperations.DriverReactivated}' AND EXISTS (SELECT 1 FROM Drivers "
            + "WHERE CAST(Drivers.Id AS TEXT) = NEW.EntityId AND Drivers.IsActive = 1 "
            + "AND Drivers.DeactivationReason IS NULL AND Drivers.DeactivatedAtUtc IS NULL "
            + "AND Drivers.DeactivatedByUserId IS NULL AND Drivers.DeactivatedByName IS NULL "
            + "AND Drivers.Version = 4) "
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
