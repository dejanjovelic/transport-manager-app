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

// The exact expiry-warning boundaries need a fixed server date; the web host's services use the
// system clock, so they are tested in VehicleServiceTests. Here the dates are far in the past
// or future, so the results do not depend on today.
public sealed class VehicleListTests
{
    private const string Password = "Privremena1!";

    [Theory]
    [InlineData(UserRoles.Administrator)]
    [InlineData(UserRoles.Operator)]
    [InlineData(UserRoles.Viewer)]
    public async Task Every_role_with_a_normal_session_gets_the_list(string role)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedVehicleAsync(factory, "BG 253-KL");
        using var client = await SignInNewUserAsync(factory, role);

        using var body = await GetListAsync(client, string.Empty);

        Assert.Equal(["BG 253-KL"], Plates(body));
    }

    [Fact]
    public async Task Anonymous_request_is_rejected_with_an_empty_401()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = factory.CreateHttpsClient();

        var response = await client.GetAsync("/api/vehicles");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        AssertNoStore(response);
    }

    [Fact]
    public async Task Restricted_session_is_rejected_with_an_empty_403()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedUserAsync(factory, "privremeni", [UserRoles.Administrator], mustChangePassword: true);
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, "privremeni");

        var response = await client.GetAsync("/api/vehicles");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        AssertNoStore(response);
    }

    [Fact]
    public async Task Default_view_has_only_active_vehicles_in_serbian_alphabetical_plate_order()
    {
        await using var factory = await CreateFactoryAsync();
        // Seeded in an order unrelated to the expected one. Several pairs sort differently in
        // Serbian than character by character (LZ < LJ, NZ < NJ, DZ < DŽ < Đ, C < Č < Ć), and
        // ordinal comparison puts every letter with a caron or accent after Z.
        string[] plates =
        [
            "ŽA 1-AA", "NJ 1-AA", "LJ 1-AA", "DŽ 1-AA", "ĆA 1-AA", "ZA 1-AA", "NZ 1-AA", "LZ 1-AA",
            "DZ 1-AA", "ČA 1-AA", "ŠA 1-AA", "ĐA 1-AA", "DA 1-AA", "CA 1-AA", "SA 1-AA"
        ];
        foreach (var plate in plates)
        {
            await SeedVehicleAsync(factory, plate);
        }

        await SeedVehicleAsync(factory, "AA 1-AA", isActive: false);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var body = await GetListAsync(client, string.Empty);

        Assert.Equal(
            [
                "CA 1-AA", "ČA 1-AA", "ĆA 1-AA", "DA 1-AA", "DZ 1-AA", "DŽ 1-AA", "ĐA 1-AA", "LZ 1-AA",
                "LJ 1-AA", "NZ 1-AA", "NJ 1-AA", "SA 1-AA", "ŠA 1-AA", "ZA 1-AA", "ŽA 1-AA"
            ],
            Plates(body));
        Assert.All(Items(body), item => Assert.True(item.GetProperty("isActive").GetBoolean()));
        AssertPaging(body, page: 1, itemCount: 15, totalCount: 15, totalPages: 1);
    }

    [Fact]
    public async Task Pages_hold_at_most_25_rows_and_a_page_beyond_the_last_is_empty()
    {
        await using var factory = await CreateFactoryAsync();
        for (var index = 1; index <= 25; index++)
        {
            await SeedVehicleAsync(factory, $"BG {index:000}-AA");
        }

        await SeedVehicleAsync(factory, "BG 000-AA", isActive: false);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        using (var exactlyOnePage = await GetListAsync(client, "?page=1"))
        {
            AssertPaging(exactlyOnePage, page: 1, itemCount: 25, totalCount: 25, totalPages: 1);
        }

        using (var secondOfOne = await GetListAsync(client, "?page=2"))
        {
            AssertPaging(secondOfOne, page: 2, itemCount: 0, totalCount: 25, totalPages: 1);
        }

        await SeedVehicleAsync(factory, "BG 026-AA");

        using (var first = await GetListAsync(client, "?page=1"))
        {
            AssertPaging(first, page: 1, itemCount: 25, totalCount: 26, totalPages: 2);
        }

        using (var second = await GetListAsync(client, "?page=2"))
        {
            AssertPaging(second, page: 2, itemCount: 1, totalCount: 26, totalPages: 2);
            Assert.Equal(["BG 026-AA"], Plates(second));
        }

        using (var beyond = await GetListAsync(client, "?page=3"))
        {
            AssertPaging(beyond, page: 3, itemCount: 0, totalCount: 26, totalPages: 2);
        }

        using (var largest = await GetListAsync(client, $"?page={int.MaxValue}"))
        {
            AssertPaging(largest, page: int.MaxValue, itemCount: 0, totalCount: 26, totalPages: 2);
        }
    }

    [Fact]
    public async Task Empty_list_has_zero_pages()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedVehicleAsync(factory, "NS 101-AB", isActive: false);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var body = await GetListAsync(client, string.Empty);

        AssertPaging(body, page: 1, itemCount: 0, totalCount: 0, totalPages: 0);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public async Task Page_below_one_is_a_validation_problem_without_a_list(string page)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        var response = await client.GetAsync($"/api/vehicles?page={page}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = await ReadJsonAsync(response);
        Assert.False(body.RootElement.TryGetProperty("items", out _));
        var errors = body.RootElement.GetProperty("errors");
        Assert.Equal(["page"], errors.EnumerateObject().Select(property => property.Name));
        Assert.Equal(
            ["Broj stranice mora biti najmanje 1."],
            errors.GetProperty("page").EnumerateArray().Select(message => message.GetString()));
    }

    [Fact]
    public async Task Each_item_has_exactly_the_agreed_vehicle_fields()
    {
        await using var factory = await CreateFactoryAsync();
        var full = await SeedVehicleAsync(
            factory,
            "BG 253-KL",
            make: "Volvo",
            model: "FH16",
            startingMileage: 125000,
            registrationExpiresOn: new DateOnly(2000, 1, 1),
            nextInspectionOn: new DateOnly(2999, 12, 31),
            consumptionNorm: 32.5m,
            statusCode: VehicleStatusCodes.InService,
            version: 7);
        var minimal = await SeedVehicleAsync(factory, "NS 101-AB", startingMileage: 0, statusCode: VehicleStatusCodes.OnTrip);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var body = await GetListAsync(client, string.Empty);

        Assert.Equal(["items", "page", "pageSize", "totalCount", "totalPages"], body.RootElement.EnumerateObject().Select(property => property.Name));
        var items = Items(body);
        Assert.All(items, item => Assert.Equal(
            [
                "id", "plate", "make", "model", "startingMileage", "estimatedMileage", "registrationExpiresOn",
                "registrationExpiryWarning", "nextInspectionOn", "nextInspectionWarning", "consumptionNorm",
                "status", "currentDriver", "isActive", "deactivation", "version"
            ],
            item.EnumerateObject().Select(property => property.Name)));

        var first = items[0];
        Assert.Equal(full.Id, first.GetProperty("id").GetInt32());
        Assert.Equal("BG 253-KL", first.GetProperty("plate").GetString());
        Assert.Equal("Volvo", first.GetProperty("make").GetString());
        Assert.Equal("FH16", first.GetProperty("model").GetString());
        Assert.Equal(125000, first.GetProperty("startingMileage").GetInt32());
        Assert.Equal(125000, first.GetProperty("estimatedMileage").GetInt32());
        Assert.Equal("2000-01-01", first.GetProperty("registrationExpiresOn").GetString());
        Assert.Equal("expired", first.GetProperty("registrationExpiryWarning").GetString());
        Assert.Equal("2999-12-31", first.GetProperty("nextInspectionOn").GetString());
        Assert.Equal("none", first.GetProperty("nextInspectionWarning").GetString());
        Assert.Equal(JsonValueKind.Number, first.GetProperty("consumptionNorm").ValueKind);
        Assert.Equal(32.5m, first.GetProperty("consumptionNorm").GetDecimal());
        Assert.Equal("IN_SERVICE", first.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, first.GetProperty("currentDriver").ValueKind);
        Assert.True(first.GetProperty("isActive").GetBoolean());
        Assert.Equal(JsonValueKind.Null, first.GetProperty("deactivation").ValueKind);
        Assert.Equal(7, first.GetProperty("version").GetInt32());

        var second = items[1];
        Assert.Equal(minimal.Id, second.GetProperty("id").GetInt32());
        Assert.Equal(0, second.GetProperty("startingMileage").GetInt32());
        Assert.Equal(0, second.GetProperty("estimatedMileage").GetInt32());
        Assert.Equal(JsonValueKind.Null, second.GetProperty("registrationExpiresOn").ValueKind);
        Assert.Equal("none", second.GetProperty("registrationExpiryWarning").GetString());
        Assert.Equal(JsonValueKind.Null, second.GetProperty("nextInspectionOn").ValueKind);
        Assert.Equal("none", second.GetProperty("nextInspectionWarning").GetString());
        Assert.Equal(JsonValueKind.Null, second.GetProperty("consumptionNorm").ValueKind);
        Assert.Equal("ON_TRIP", second.GetProperty("status").GetString());
        Assert.Equal(1, second.GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task Each_status_is_returned_as_its_code()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedVehicleAsync(factory, "AA 1-AA", statusCode: VehicleStatusCodes.Available);
        await SeedVehicleAsync(factory, "BB 1-BB", statusCode: VehicleStatusCodes.InService);
        await SeedVehicleAsync(factory, "CC 1-CC", statusCode: VehicleStatusCodes.OnTrip);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        using var body = await GetListAsync(client, string.Empty);

        Assert.Equal(
            ["AVAILABLE", "IN_SERVICE", "ON_TRIP"],
            Items(body).Select(item => item.GetProperty("status").GetString()));
    }

    // The production seed is what supplies the statuses; vehicles refer to them.
    private static async Task<AuthenticationWebApplicationFactory> CreateFactoryAsync()
    {
        var factory = new AuthenticationWebApplicationFactory();
        await factory.InitializeDatabaseAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.SeedProductionDataAsync();
        return factory;
    }

    // Written directly: this slice has no endpoint that creates or deactivates a vehicle.
    private static async Task<Vehicle> SeedVehicleAsync(
        AuthenticationWebApplicationFactory factory,
        string plate,
        bool isActive = true,
        string make = "Marka",
        string model = "Model",
        int startingMileage = 1000,
        DateOnly? registrationExpiresOn = null,
        DateOnly? nextInspectionOn = null,
        decimal? consumptionNorm = null,
        string statusCode = VehicleStatusCodes.Available,
        int version = 1)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var status = await dbContext.VehicleStatuses.SingleAsync(candidate => candidate.Code == statusCode);
        var vehicle = new Vehicle
        {
            RegistrationPlate = plate,
            Make = make,
            Model = model,
            StartingMileage = startingMileage,
            RegistrationExpiresOn = registrationExpiresOn,
            NextInspectionOn = nextInspectionOn,
            ConsumptionNorm = consumptionNorm,
            Status = status,
            IsActive = isActive,
            Version = version
        };
        if (!isActive)
        {
            vehicle.DeactivationReason = "Prodato.";
            vehicle.DeactivatedAtUtc = new DateTime(2026, 9, 30, 12, 0, 0, DateTimeKind.Utc);
            vehicle.DeactivatedByUserId = "admin-id";
            vehicle.DeactivatedByName = "Petar Jović";
        }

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
        await SeedUserAsync(factory, "korisnik", [role]);
        var client = factory.CreateHttpsClient();
        await SignInAsync(client, "korisnik");
        return client;
    }

    private static async Task SignInAsync(HttpClient client, string username)
    {
        var token = await client.GetFromJsonAsync<AntiforgeryTokenDto>("/api/auth/antiforgery");
        Assert.NotNull(token);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-in")
        {
            Content = JsonContent.Create(new SignInRequestDto { Username = username, Password = Password })
        };
        request.Headers.Add("X-CSRF-TOKEN", token.RequestToken);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request)).StatusCode);
    }

    private static async Task<JsonDocument> GetListAsync(HttpClient client, string query)
    {
        var response = await client.GetAsync("/api/vehicles" + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        return await ReadJsonAsync(response);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    private static List<JsonElement> Items(JsonDocument body) =>
        body.RootElement.GetProperty("items").EnumerateArray().ToList();

    private static List<string> Plates(JsonDocument body) =>
        Items(body).Select(item => item.GetProperty("plate").GetString()!).ToList();

    private static void AssertPaging(JsonDocument body, int page, int itemCount, int totalCount, int totalPages)
    {
        Assert.Equal(page, body.RootElement.GetProperty("page").GetInt32());
        Assert.Equal(25, body.RootElement.GetProperty("pageSize").GetInt32());
        Assert.Equal(itemCount, body.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(totalCount, body.RootElement.GetProperty("totalCount").GetInt32());
        Assert.Equal(totalPages, body.RootElement.GetProperty("totalPages").GetInt32());
    }

    private static void AssertNoStore(HttpResponseMessage response)
    {
        Assert.True(response.Headers.CacheControl?.NoStore, "Cache-Control must contain no-store.");
        Assert.Contains("no-cache", response.Headers.Pragma.Select(value => value.Name));
    }
}
