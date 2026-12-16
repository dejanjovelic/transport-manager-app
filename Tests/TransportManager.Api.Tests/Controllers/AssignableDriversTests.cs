using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Startup;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Controllers;

/// <summary>
/// <c>GET /api/drivers/assignable</c>: the driver picker's list, without paging, as a plain list of
/// driver records (decided by the user on 2026-12-16, vehicles-and-drivers Slice 08).
/// </summary>
public sealed class AssignableDriversTests
{
    private const string Password = "Privremena1!";
    private const string Username = "korisnik";

    // Serbian order: C before Č before Ć; invariant and ordinal orders put Čolić or Ćirić elsewhere.
    // Two drivers with the same name keep their identifier order.
    [Fact]
    public async Task With_a_vehicle_lists_free_drivers_and_its_own_driver_in_the_serbian_order_without_drivers_on_other_vehicles()
    {
        await using var factory = await CreateFactoryAsync();
        var colic = await SeedDriverAsync(factory, "Ana", "Čolić");
        var cvetkovic = await SeedDriverAsync(factory, "Marko", "Cvetković");
        var ciric = await SeedDriverAsync(factory, "Jovan", "Ćirić");
        var firstPetar = await SeedDriverAsync(factory, "Petar", "Cvetković");
        var secondPetar = await SeedDriverAsync(factory, "Petar", "Cvetković");
        var onOther = await SeedDriverAsync(factory, "Aca", "Aćimović");
        var vehicle = await SeedVehicleAsync(factory, "NS 101-AB", currentDriverId: ciric.Id);
        await SeedVehicleAsync(factory, "BG 253-KL", currentDriverId: onOther.Id);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        var response = await client.GetAsync($"/api/drivers/assignable?vehicleId={vehicle.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(JsonValueKind.Array, body.RootElement.ValueKind);
        var items = body.RootElement.EnumerateArray().ToList();
        Assert.Equal(
            [cvetkovic.Id, firstPetar.Id, secondPetar.Id, colic.Id, ciric.Id],
            items.Select(item => item.GetProperty("id").GetInt32()));
        Assert.All(items, item => Assert.Equal(
            ["id", "firstName", "lastName", "phoneNumber", "note", "currentVehicle", "isActive", "deactivation", "version"],
            item.EnumerateObject().Select(property => property.Name)));
        var own = items.Single(item => item.GetProperty("id").GetInt32() == ciric.Id);
        Assert.Equal(vehicle.Id, own.GetProperty("currentVehicle").GetProperty("id").GetInt32());
        Assert.Equal("NS 101-AB", own.GetProperty("currentVehicle").GetProperty("plate").GetString());
    }

    // Decided by the user on 2026-12-16: the call without vehicleId is built in Slice 08.
    [Fact]
    public async Task Without_a_vehicle_lists_only_free_drivers()
    {
        await using var factory = await CreateFactoryAsync();
        var free = await SeedDriverAsync(factory, "Ana", "Ilić");
        var assigned = await SeedDriverAsync(factory, "Marko", "Petrović");
        await SeedVehicleAsync(factory, "NS 101-AB", currentDriverId: assigned.Id);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        using var body = await ReadJsonAsync(await client.GetAsync("/api/drivers/assignable"));

        Assert.Equal([free.Id], body.RootElement.EnumerateArray().Select(item => item.GetProperty("id").GetInt32()));
    }

    [Fact]
    public async Task With_a_vehicle_without_a_driver_lists_only_free_drivers()
    {
        await using var factory = await CreateFactoryAsync();
        var free = await SeedDriverAsync(factory, "Ana", "Ilić");
        var assigned = await SeedDriverAsync(factory, "Marko", "Petrović");
        await SeedVehicleAsync(factory, "BG 253-KL", currentDriverId: assigned.Id);
        var vehicle = await SeedVehicleAsync(factory, "NS 101-AB");
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        using var body = await ReadJsonAsync(await client.GetAsync($"/api/drivers/assignable?vehicleId={vehicle.Id}"));

        Assert.Equal([free.Id], body.RootElement.EnumerateArray().Select(item => item.GetProperty("id").GetInt32()));
    }

    [Fact]
    public async Task Unknown_vehicle_returns_404_vehicle_not_found()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedDriverAsync(factory, "Ana", "Ilić");
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await client.GetAsync("/api/drivers/assignable?vehicleId=999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal("VEHICLE_NOT_FOUND", body.RootElement.GetProperty("code").GetString());
        Assert.Equal("Vozilo nije pronađeno.", body.RootElement.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Anonymous_request_gets_an_empty_401()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = factory.CreateHttpsClient();

        var response = await client.GetAsync("/api/drivers/assignable");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Restricted_session_gets_an_empty_403()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedUserAsync(factory, "privremeni", [UserRoles.Administrator], mustChangePassword: true);
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, "privremeni");

        var response = await client.GetAsync("/api/drivers/assignable");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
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

    // Written directly, so the list is tested without the write endpoints.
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

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    private static void AssertNoStore(HttpResponseMessage response)
    {
        Assert.True(response.Headers.CacheControl?.NoStore, "Cache-Control must contain no-store.");
        Assert.Contains("no-cache", response.Headers.Pragma.Select(value => value.Name));
    }
}
