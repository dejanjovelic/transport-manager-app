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

    [Fact]
    public async Task Status_filter_lists_active_inactive_or_all_vehicles_and_defaults_to_active()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedVehicleAsync(factory, "AA 1-AA");
        await SeedVehicleAsync(factory, "BB 1-BB", isActive: false);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        await AssertPlatesAsync(client, string.Empty, "AA 1-AA");
        await AssertPlatesAsync(client, "?status=active", "AA 1-AA");
        await AssertPlatesAsync(client, "?status=inactive", "BB 1-BB");
        await AssertPlatesAsync(client, "?status=all", "AA 1-AA", "BB 1-BB");
    }

    [Fact]
    public async Task Operational_status_filter_lists_only_vehicles_with_that_status_and_combines_with_the_status_filter()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedVehicleAsync(factory, "AA 1-AA", statusCode: VehicleStatusCodes.Available);
        await SeedVehicleAsync(factory, "BB 1-BB", statusCode: VehicleStatusCodes.InService);
        await SeedVehicleAsync(factory, "CC 1-CC", statusCode: VehicleStatusCodes.OnTrip);
        await SeedVehicleAsync(factory, "DD 1-DD", statusCode: VehicleStatusCodes.InService, isActive: false);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        await AssertPlatesAsync(client, "?operationalStatus=IN_SERVICE", "BB 1-BB");
        await AssertPlatesAsync(client, "?operationalStatus=in_service", "BB 1-BB");
        await AssertPlatesAsync(client, "?operationalStatus=AVAILABLE", "AA 1-AA");
        await AssertPlatesAsync(client, "?operationalStatus=ON_TRIP", "CC 1-CC");
        await AssertPlatesAsync(client, "?operationalStatus=IN_SERVICE&status=inactive", "DD 1-DD");
        await AssertPlatesAsync(client, "?operationalStatus=IN_SERVICE&status=all", "BB 1-BB", "DD 1-DD");
        await AssertPlatesAsync(client, string.Empty, "AA 1-AA", "BB 1-BB", "CC 1-CC");
    }

    // The exact warning boundaries on a fixed server date are tested in VehicleServiceTests.
    [Fact]
    public async Task Warning_filter_keeps_exactly_the_vehicles_with_an_expired_or_expiring_date()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedVehicleAsync(factory, "AA 1-AA", registrationExpiresOn: new DateOnly(2000, 1, 1), nextInspectionOn: new DateOnly(2999, 1, 1));
        await SeedVehicleAsync(factory, "BB 1-BB", nextInspectionOn: new DateOnly(2000, 1, 1), statusCode: VehicleStatusCodes.InService);
        await SeedVehicleAsync(factory, "CC 1-CC", registrationExpiresOn: new DateOnly(2999, 1, 1), nextInspectionOn: new DateOnly(2999, 1, 1));
        await SeedVehicleAsync(factory, "DD 1-DD");
        await SeedVehicleAsync(factory, "EE 1-EE", registrationExpiresOn: new DateOnly(2000, 1, 1), isActive: false);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        await AssertPlatesAsync(client, "?warningsOnly=true", "AA 1-AA", "BB 1-BB");
        await AssertPlatesAsync(client, "?warningsOnly=false", "AA 1-AA", "BB 1-BB", "CC 1-CC", "DD 1-DD");
        await AssertPlatesAsync(client, "?warningsOnly=true&operationalStatus=IN_SERVICE", "BB 1-BB");
        await AssertPlatesAsync(client, "?warningsOnly=true&status=all", "AA 1-AA", "BB 1-BB", "EE 1-EE");
    }

    // Plate, make, model, and the current driver's first and last name, with Serbian casing that
    // does not ignore diacritics: "ša" finds Š, "sa" does not.
    [Theory]
    [InlineData("253", new[] { "BG 253-KL" })]
    [InlineData("  253  ", new[] { "BG 253-KL" })]
    [InlineData("petrović", new[] { "BG 253-KL" })]
    [InlineData("PETROVIĆ", new[] { "BG 253-KL" })]
    [InlineData("petrovic", new string[0])]
    [InlineData("marko", new[] { "BG 253-KL" })]
    [InlineData("iveco", new[] { "NS 101-AB" })]
    [InlineData("DAILY", new[] { "NS 101-AB" })]
    [InlineData("ša", new[] { "ŠA 1-AA" })]
    [InlineData("š", new[] { "ŠA 1-AA" })]
    [InlineData("sa", new string[0])]
    [InlineData("đ", new[] { "ŠA 1-AA" })]
    [InlineData("d", new[] { "NS 101-AB" })]
    [InlineData("ljubić", new[] { "ŠA 1-AA" })]
    [InlineData("l", new[] { "BG 253-KL", "NS 101-AB", "ŠA 1-AA" })]
    [InlineData("neaktivno", new string[0])]
    public async Task Search_matches_plate_make_model_and_current_driver_name_with_serbian_casing(string search, string[] expected)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedVehicleAsync(factory, "BG 253-KL", make: "Volvo", model: "FH16", driver: ("Marko", "Petrović"));
        await SeedVehicleAsync(factory, "NS 101-AB", make: "Iveco", model: "Daily");
        await SeedVehicleAsync(factory, "ŠA 1-AA", make: "MAN", model: "TGX", driver: ("Đorđe", "Ljubić"));
        await SeedVehicleAsync(factory, "ZR 9-ZZ", make: "Neaktivno", model: "Vozilo", isActive: false);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        await AssertPlatesAsync(client, "?search=" + Uri.EscapeDataString(search), expected);
    }

    [Fact]
    public async Task Blank_search_returns_the_unfiltered_view_and_search_combines_with_the_status_filter()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedVehicleAsync(factory, "BG 253-KL");
        await SeedVehicleAsync(factory, "BG 254-KL", isActive: false);
        await SeedVehicleAsync(factory, "NS 101-AB");
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        await AssertPlatesAsync(client, "?search=%20%20%20", "BG 253-KL", "NS 101-AB");
        await AssertPlatesAsync(client, "?search=bg&status=all", "BG 253-KL", "BG 254-KL");
        await AssertPlatesAsync(client, "?search=bg", "BG 253-KL");
    }

    // Make and model ignore letter case (VOLVO and Volvo are one group ordered by model) and
    // follow the Serbian alphabet (Č after C, not after Z); equal make and model fall back to the
    // plate. The vehicles are seeded in an order unrelated to the expected one.
    [Fact]
    public async Task Make_and_model_sort_ignores_case_follows_the_serbian_alphabet_and_ends_with_the_plate()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedVehicleAsync(factory, "EE 1-EE", make: "Volvo", model: "FH12");
        await SeedVehicleAsync(factory, "AA 1-AA", make: "Volvo", model: "FH16");
        await SeedVehicleAsync(factory, "BB 1-BB", make: "VOLVO", model: "fh12");
        await SeedVehicleAsync(factory, "CC 1-CC", make: "Čelik", model: "X");
        await SeedVehicleAsync(factory, "DD 1-DD", make: "Cegla", model: "Z");
        await SeedVehicleAsync(factory, "FF 1-FF", make: "Zastava", model: "A");
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        await AssertPlatesAsync(
            client,
            "?sort=makeModel",
            ordered: true,
            "DD 1-DD", "CC 1-CC", "BB 1-BB", "EE 1-EE", "AA 1-AA", "FF 1-FF");
    }

    // Equal mileages fall back to the plate in the Serbian alphabet (ČA before DA; ordinal order
    // would put DA first).
    [Fact]
    public async Task Estimated_mileage_sort_is_ascending_and_ends_with_the_plate()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedVehicleAsync(factory, "DA 1-AA", startingMileage: 5000);
        await SeedVehicleAsync(factory, "AA 1-AA", startingMileage: 120000);
        await SeedVehicleAsync(factory, "ČA 1-AA", startingMileage: 5000);
        await SeedVehicleAsync(factory, "ZA 1-AA", startingMileage: 0);
        await SeedVehicleAsync(factory, "BA 1-AA", startingMileage: 9000);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        await AssertPlatesAsync(
            client,
            "?sort=estimatedMileage",
            ordered: true,
            "ZA 1-AA", "ČA 1-AA", "DA 1-AA", "BA 1-AA", "AA 1-AA");
    }

    // The earlier of the two dates decides (CC's inspection, not its later registration), so the
    // expired date comes first; equal dates fall back to the plate; vehicles without either date
    // come last, also ordered by plate.
    [Fact]
    public async Task Nearest_expiration_sort_uses_the_earlier_date_puts_expired_first_and_vehicles_without_dates_last()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedVehicleAsync(factory, "DA 1-AA");
        await SeedVehicleAsync(factory, "FF 1-FF", registrationExpiresOn: new DateOnly(2029, 1, 1));
        await SeedVehicleAsync(factory, "AA 1-AA", registrationExpiresOn: new DateOnly(2030, 1, 1));
        await SeedVehicleAsync(factory, "ČA 1-AA");
        await SeedVehicleAsync(factory, "CC 1-CC", registrationExpiresOn: new DateOnly(2031, 1, 1), nextInspectionOn: new DateOnly(2029, 1, 1));
        await SeedVehicleAsync(factory, "ZZ 1-ZZ", nextInspectionOn: new DateOnly(2000, 5, 1));
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        await AssertPlatesAsync(
            client,
            "?sort=nearestExpiration",
            ordered: true,
            "ZZ 1-ZZ", "CC 1-CC", "FF 1-FF", "AA 1-AA", "ČA 1-AA", "DA 1-AA");
    }

    [Theory]
    [InlineData("status=1", "status")]
    [InlineData("status=active,inactive", "status")]
    [InlineData("status=aktivna", "status")]
    [InlineData("status=active&status=all", "status")]
    [InlineData("operationalStatus=0", "operationalStatus")]
    [InlineData("operationalStatus=InService", "operationalStatus")]
    [InlineData("operationalStatus=OnTrip", "operationalStatus")]
    [InlineData("operationalStatus=Slobodno", "operationalStatus")]
    [InlineData("operationalStatus=AVAILABLE,ON_TRIP", "operationalStatus")]
    [InlineData("operationalStatus=ON_TRIP&operationalStatus=ON_TRIP", "operationalStatus")]
    [InlineData("warningsOnly=1", "warningsOnly")]
    [InlineData("warningsOnly=0", "warningsOnly")]
    [InlineData("warningsOnly=yes", "warningsOnly")]
    [InlineData("warningsOnly=true,false", "warningsOnly")]
    [InlineData("warningsOnly=true&warningsOnly=true", "warningsOnly")]
    [InlineData("sort=1", "sort")]
    [InlineData("sort=make_model", "sort")]
    [InlineData("sort=plate,makeModel", "sort")]
    [InlineData("sort=plate&sort=makeModel", "sort")]
    public async Task Unknown_numeric_combined_or_repeated_values_are_a_validation_problem_without_a_list(
        string query,
        string parameter)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        var response = await client.GetAsync("/api/vehicles?" + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = await ReadJsonAsync(response);
        Assert.False(body.RootElement.TryGetProperty("items", out _));
        Assert.Equal([parameter], body.RootElement.GetProperty("errors").EnumerateObject().Select(property => property.Name));
    }

    [Theory]
    [InlineData("?status=ALL", new[] { "AA 1-AA", "BB 1-BB", "CC 1-CC" })]
    [InlineData("?status=Inactive", new[] { "BB 1-BB" })]
    [InlineData("?operationalStatus=on_trip", new[] { "AA 1-AA" })]
    [InlineData("?warningsOnly=TRUE", new[] { "AA 1-AA" })]
    [InlineData("?warningsOnly=False", new[] { "AA 1-AA", "CC 1-CC" })]
    [InlineData("?sort=MAKEMODEL", new[] { "CC 1-CC", "AA 1-AA" })]
    [InlineData("?sort=nearestexpiration", new[] { "AA 1-AA", "CC 1-CC" })]
    [InlineData("?sort=EstimatedMileage", new[] { "CC 1-CC", "AA 1-AA" })]
    [InlineData("?sort=PLATE", new[] { "AA 1-AA", "CC 1-CC" })]
    [InlineData("?status=&operationalStatus=&warningsOnly=&sort=&search=", new[] { "AA 1-AA", "CC 1-CC" })]
    public async Task Listed_names_in_any_case_are_accepted_and_empty_values_count_as_absent(string query, string[] expected)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedVehicleAsync(factory, "AA 1-AA", make: "Volvo", startingMileage: 9000, registrationExpiresOn: new DateOnly(2000, 1, 1), statusCode: VehicleStatusCodes.OnTrip);
        await SeedVehicleAsync(factory, "BB 1-BB", isActive: false);
        await SeedVehicleAsync(factory, "CC 1-CC", make: "Iveco", startingMileage: 10);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        await AssertPlatesAsync(client, query, ordered: true, expected);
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

    // Written directly, so a test can set any state, date, and driver in one step.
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
        int version = 1,
        (string FirstName, string LastName)? driver = null)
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
        if (driver is { } name)
        {
            vehicle.CurrentDriver = new Driver { FirstName = name.FirstName, LastName = name.LastName };
        }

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

    /// <summary>The plates of the default first page for <paramref name="query"/>, in any order.</summary>
    private static Task AssertPlatesAsync(HttpClient client, string query, params string[] expected) =>
        AssertPlatesAsync(client, query, ordered: false, expected);

    private static async Task AssertPlatesAsync(HttpClient client, string query, bool ordered, params string[] expected)
    {
        using var body = await GetListAsync(client, query);
        var plates = Plates(body);
        if (ordered)
        {
            Assert.Equal(expected, plates);
        }
        else
        {
            Assert.Equal(expected.Order(StringComparer.Ordinal), plates.Order(StringComparer.Ordinal));
        }

        Assert.Equal(expected.Length, body.RootElement.GetProperty("totalCount").GetInt32());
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
