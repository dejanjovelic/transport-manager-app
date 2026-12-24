using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Controllers;

public sealed class DriverListTests
{
    private const string Password = "Privremena1!";

    [Theory]
    [InlineData(UserRoles.Administrator)]
    [InlineData(UserRoles.Operator)]
    [InlineData(UserRoles.Viewer)]
    public async Task Every_role_with_a_normal_session_gets_the_list(string role)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedDriverAsync(factory, "Marko", "Petrović");
        await SeedUserAsync(factory, "korisnik", [role]);
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, "korisnik");

        using var body = await GetListAsync(client, string.Empty);

        Assert.Equal(["Petrović"], LastNames(body));
    }

    [Fact]
    public async Task Anonymous_request_is_rejected_with_an_empty_401()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = factory.CreateHttpsClient();

        var response = await client.GetAsync("/api/drivers");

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

        var response = await client.GetAsync("/api/drivers");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        AssertNoStore(response);
    }

    [Fact]
    public async Task Default_view_has_only_active_drivers_in_serbian_alphabetical_order()
    {
        await using var factory = await CreateFactoryAsync();
        // Seeded in an order unrelated to the expected one. Several pairs sort differently in
        // Serbian than letter by letter (Lukić < Ljubić, Novak < Njegoš, Dzinić < Džajić,
        // Čolić < Ćirić), and ordinal comparison puts every letter with a caron after Z.
        string[] lastNames =
        [
            "Žarić", "Njegoš", "Ljubić", "Džajić", "Ćirić", "Zarić", "Novak", "Lukić", "Dzinić",
            "Čolić", "Šarić", "Nikolić", "Đorđević", "Dubić", "Cvetić", "Sarić", "Dimić"
        ];
        foreach (var lastName in lastNames)
        {
            await SeedDriverAsync(factory, "Ime", lastName);
        }

        // Same last name: the first name decides, also in the Serbian alphabet (Č < Ć, while
        // ordinal comparison puts Ć first).
        await SeedDriverAsync(factory, "Ćamil", "Petrović");
        await SeedDriverAsync(factory, "Čedomir", "Petrović");
        await SeedDriverAsync(factory, "Aleksa", "Aaković", isActive: false);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var body = await GetListAsync(client, string.Empty);

        Assert.Equal(
            [
                "Cvetić", "Čolić", "Ćirić", "Dimić", "Dubić", "Dzinić", "Džajić", "Đorđević", "Lukić",
                "Ljubić", "Nikolić", "Novak", "Njegoš", "Petrović", "Petrović", "Sarić", "Šarić", "Zarić",
                "Žarić"
            ],
            LastNames(body));
        var petrovic = Items(body).Where(item => item.GetProperty("lastName").GetString() == "Petrović");
        Assert.Equal(["Čedomir", "Ćamil"], petrovic.Select(item => item.GetProperty("firstName").GetString()));
        Assert.All(Items(body), item => Assert.True(item.GetProperty("isActive").GetBoolean()));
        AssertPaging(body, page: 1, itemCount: 19, totalCount: 19, totalPages: 1);
    }

    [Fact]
    public async Task Drivers_with_the_same_name_keep_identifier_order_across_pages()
    {
        await using var factory = await CreateFactoryAsync();
        for (var index = 0; index < 30; index++)
        {
            await SeedDriverAsync(factory, "Marko", "Marković");
        }

        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        using var first = await GetListAsync(client, "?page=1");
        using var second = await GetListAsync(client, "?page=2");
        using var firstAgain = await GetListAsync(client, "?page=1");

        var ids = Ids(first).Concat(Ids(second)).ToList();
        Assert.Equal(30, ids.Distinct().Count());
        Assert.Equal(ids.Order().ToList(), ids);
        Assert.Equal(Ids(first), Ids(firstAgain));
    }

    [Fact]
    public async Task Pages_hold_at_most_25_rows_and_a_page_beyond_the_last_is_empty()
    {
        await using var factory = await CreateFactoryAsync();
        for (var index = 1; index <= 25; index++)
        {
            await SeedDriverAsync(factory, "Ime", $"Prezime{index:00}");
        }

        await SeedDriverAsync(factory, "Ime", "Prezime00", isActive: false);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        using (var exactlyOnePage = await GetListAsync(client, "?page=1"))
        {
            AssertPaging(exactlyOnePage, page: 1, itemCount: 25, totalCount: 25, totalPages: 1);
        }

        using (var secondOfOne = await GetListAsync(client, "?page=2"))
        {
            AssertPaging(secondOfOne, page: 2, itemCount: 0, totalCount: 25, totalPages: 1);
        }

        await SeedDriverAsync(factory, "Ime", "Prezime26");

        using (var first = await GetListAsync(client, "?page=1"))
        {
            AssertPaging(first, page: 1, itemCount: 25, totalCount: 26, totalPages: 2);
        }

        using (var second = await GetListAsync(client, "?page=2"))
        {
            AssertPaging(second, page: 2, itemCount: 1, totalCount: 26, totalPages: 2);
            Assert.Equal(["Prezime26"], LastNames(second));
        }

        using (var beyond = await GetListAsync(client, "?page=3"))
        {
            AssertPaging(beyond, page: 3, itemCount: 0, totalCount: 26, totalPages: 2);
        }

        using (var largest = await GetListAsync(client, $"?page={int.MaxValue}"))
        {
            AssertPaging(largest, page: int.MaxValue, itemCount: 0, totalCount: 26, totalPages: 2);
        }

        // (100000001 - 1) * 25 does not fit in an int and would wrap to a negative offset.
        using (var wrapping = await GetListAsync(client, "?page=100000001"))
        {
            AssertPaging(wrapping, page: 100000001, itemCount: 0, totalCount: 26, totalPages: 2);
        }
    }

    [Fact]
    public async Task Empty_list_has_zero_pages()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedDriverAsync(factory, "Ime", "Neaktivić", isActive: false);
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

        var response = await client.GetAsync($"/api/drivers?page={page}");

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
    public async Task Each_item_has_exactly_the_agreed_driver_fields()
    {
        await using var factory = await CreateFactoryAsync();
        var full = await SeedDriverAsync(factory, "Marko", "Anić", phoneNumber: "064 123 4567", note: "Vozi noću.\nC kategorija");
        var minimal = await SeedDriverAsync(factory, "Ana", "Bojić");
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var body = await GetListAsync(client, string.Empty);

        Assert.Equal(["items", "page", "pageSize", "totalCount", "totalPages"], body.RootElement.EnumerateObject().Select(property => property.Name));
        var items = Items(body);
        Assert.All(items, item => Assert.Equal(
            ["id", "firstName", "lastName", "phoneNumber", "note", "currentVehicle", "isActive", "deactivation", "version"],
            item.EnumerateObject().Select(property => property.Name)));
        Assert.Equal(JsonValueKind.Number, items[0].GetProperty("id").ValueKind);
        Assert.Equal(full.Id, items[0].GetProperty("id").GetInt32());
        Assert.Equal("Marko", items[0].GetProperty("firstName").GetString());
        Assert.Equal("Anić", items[0].GetProperty("lastName").GetString());
        Assert.Equal("064 123 4567", items[0].GetProperty("phoneNumber").GetString());
        Assert.Equal("Vozi noću.\nC kategorija", items[0].GetProperty("note").GetString());
        Assert.Equal(JsonValueKind.Null, items[0].GetProperty("currentVehicle").ValueKind);
        Assert.True(items[0].GetProperty("isActive").GetBoolean());
        Assert.Equal(JsonValueKind.Null, items[0].GetProperty("deactivation").ValueKind);
        Assert.Equal(1, items[0].GetProperty("version").GetInt32());
        Assert.Equal(minimal.Id, items[1].GetProperty("id").GetInt32());
        Assert.Equal(JsonValueKind.Null, items[1].GetProperty("phoneNumber").ValueKind);
        Assert.Equal(JsonValueKind.Null, items[1].GetProperty("note").ValueKind);
        Assert.Equal(JsonValueKind.Null, items[1].GetProperty("deactivation").ValueKind);
    }

    [Fact]
    public async Task Item_carries_the_stored_version()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedDriverAsync(factory, "Marko", "Petrović", version: 7);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var body = await GetListAsync(client, string.Empty);

        Assert.Equal(7, Assert.Single(Items(body)).GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task Status_filter_lists_active_inactive_or_all_drivers_and_defaults_to_active()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedDriverAsync(factory, "Ana", "Aktivna");
        await SeedDriverAsync(factory, "Nikola", "Neaktivni", isActive: false);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var byDefault = await GetListAsync(client, string.Empty);
        using var active = await GetListAsync(client, "?status=active");
        using var inactive = await GetListAsync(client, "?status=inactive");
        using var all = await GetListAsync(client, "?status=all");

        Assert.Equal(["Aktivna"], LastNames(byDefault));
        Assert.Equal(["Aktivna"], LastNames(active));
        Assert.Equal(["Neaktivni"], LastNames(inactive));
        Assert.False(Assert.Single(Items(inactive)).GetProperty("isActive").GetBoolean());
        Assert.Equal(["Aktivna", "Neaktivni"], LastNames(all));
    }

    [Fact]
    public async Task Assignment_filter_lists_drivers_with_or_without_a_vehicle_and_combines_with_the_status_filter()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedDriverAsync(factory, "Ana", "Avić", vehiclePlate: "BG 253-KL");
        await SeedDriverAsync(factory, "Bora", "Bez");
        await SeedDriverAsync(factory, "Ceca", "Cvetić", vehiclePlate: "NS 101-AB");
        // A deactivated driver is taken off their vehicle, so an inactive driver never has one.
        await SeedDriverAsync(factory, "Dejan", "Dimić", isActive: false);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var all = await GetListAsync(client, "?assignment=all");
        using var assigned = await GetListAsync(client, "?assignment=assigned");
        using var unassigned = await GetListAsync(client, "?assignment=unassigned");
        using var everyUnassigned = await GetListAsync(client, "?status=all&assignment=unassigned");
        using var inactiveAssigned = await GetListAsync(client, "?status=inactive&assignment=assigned");
        using var inactiveUnassigned = await GetListAsync(client, "?status=inactive&assignment=unassigned");

        Assert.Equal(["Avić", "Bez", "Cvetić"], LastNames(all));
        Assert.Equal(["Avić", "Cvetić"], LastNames(assigned));
        Assert.Equal(["Bez"], LastNames(unassigned));
        Assert.Equal(["Bez", "Dimić"], LastNames(everyUnassigned));
        Assert.Empty(Items(inactiveAssigned));
        Assert.Equal(["Dimić"], LastNames(inactiveUnassigned));
    }

    [Theory]
    [InlineData("petrović", new[] { "Petrović" })]
    [InlineData("  PETROVIĆ  ", new[] { "Petrović" })]
    [InlineData("petrovic", new string[0])]
    [InlineData("marko", new[] { "Petrović" })]
    [InlineData("253", new[] { "Petrović" })]
    [InlineData("bg 253-kl", new[] { "Petrović" })]
    [InlineData("š", new[] { "Šarić" })]
    [InlineData("Š", new[] { "Šarić" })]
    [InlineData("s", new[] { "Stojanović-Radovanović" })]
    [InlineData("ljubomir", new[] { "Šarić" })]
    [InlineData("l", new[] { "Petrović", "Šarić" })]
    [InlineData("0641234", new[] { "Petrović", "Šarić" })]
    [InlineData("064-1234", new[] { "Petrović", "Šarić" })]
    [InlineData("064 / 123 - 4", new[] { "Petrović", "Šarić" })]
    [InlineData("4567", new[] { "Petrović", "Šarić" })]
    [InlineData("011", new[] { "Stojanović-Radovanović" })]
    [InlineData("11/22", new[] { "Stojanović-Radovanović" })]
    [InlineData("0642", new string[0])]
    [InlineData("neaktivni", new string[0])]
    public async Task Search_matches_names_phone_without_separators_and_vehicle_plate_with_serbian_casing(
        string search,
        string[] expected)
    {
        await using var factory = await SeedSearchDriversAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var body = await GetListAsync(client, "?search=" + Uri.EscapeDataString(search));

        Assert.Equal(expected, LastNames(body));
    }

    // Šarić has separators only in the phone number, Petrović also in the plate, and
    // Stojanović-Radovanović in the last name, so a hyphen still finds those two through the plate
    // and the name; "- /" occurs in no name or plate.
    [Theory]
    [InlineData("-", new[] { "Petrović", "Stojanović-Radovanović" })]
    [InlineData("/", new string[0])]
    [InlineData(" - / ", new string[0])]
    public async Task Search_of_only_phone_separators_does_not_match_phone_numbers(string search, string[] expected)
    {
        await using var factory = await SeedSearchDriversAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var body = await GetListAsync(client, "?search=" + Uri.EscapeDataString(search));

        Assert.Equal(expected, LastNames(body));
    }

    [Fact]
    public async Task Found_phone_number_is_returned_as_entered()
    {
        await using var factory = await SeedSearchDriversAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var body = await GetListAsync(client, "?search=0641234");

        Assert.Equal(
            ["064 123 4567", "064/123-4567"],
            Items(body).Select(item => item.GetProperty("phoneNumber").GetString()));
    }

    [Fact]
    public async Task Blank_search_returns_the_unfiltered_view_and_search_combines_with_the_filters()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedDriverAsync(factory, "Marko", "Petrović", vehiclePlate: "BG 253-KL");
        await SeedDriverAsync(factory, "Marko", "Marković");
        await SeedDriverAsync(factory, "Marko", "Nikolić", isActive: false);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var blank = await GetListAsync(client, "?search=%20%20");
        using var activeMarko = await GetListAsync(client, "?search=marko");
        using var everyMarko = await GetListAsync(client, "?search=marko&status=all");
        using var assignedMarko = await GetListAsync(client, "?search=marko&assignment=assigned");

        Assert.Equal(["Marković", "Petrović"], LastNames(blank));
        Assert.Equal(["Marković", "Petrović"], LastNames(activeMarko));
        Assert.Equal(["Marković", "Nikolić", "Petrović"], LastNames(everyMarko));
        Assert.Equal(["Petrović"], LastNames(assignedMarko));
    }

    [Fact]
    public async Task First_name_sort_follows_the_serbian_alphabet_and_breaks_ties_by_last_name()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedDriverAsync(factory, "Ćamil", "Avić");
        await SeedDriverAsync(factory, "Ljubomir", "Avić");
        await SeedDriverAsync(factory, "Čedomir", "Avić");
        await SeedDriverAsync(factory, "Luka", "Žarić");
        await SeedDriverAsync(factory, "Luka", "Šarić");
        await SeedDriverAsync(factory, "Luka", "Sarić");
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var body = await GetListAsync(client, "?sort=firstName");

        Assert.Equal(
            ["Čedomir Avić", "Ćamil Avić", "Luka Sarić", "Luka Šarić", "Luka Žarić", "Ljubomir Avić"],
            FullNames(body));
    }

    [Fact]
    public async Task Vehicle_plate_sort_follows_the_serbian_alphabet_and_puts_drivers_without_a_vehicle_last()
    {
        await using var factory = await CreateFactoryAsync();
        // Seeded so that neither the identifier nor the last name gives the expected order.
        await SeedDriverAsync(factory, "Ana", "Avić");
        await SeedDriverAsync(factory, "Bora", "Bez", vehiclePlate: "ŠA 1-AA");
        await SeedDriverAsync(factory, "Ceca", "Cvetić", vehiclePlate: "ZA 1-AA");
        await SeedDriverAsync(factory, "Ana", "Aaković");
        await SeedDriverAsync(factory, "Dejan", "Dimić", vehiclePlate: "SA 1-AA");
        await SeedDriverAsync(factory, "Ema", "Erić", vehiclePlate: "LJ 1-AA");
        await SeedDriverAsync(factory, "Filip", "Filić", vehiclePlate: "LZ 1-AA");
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var body = await GetListAsync(client, "?sort=vehiclePlate");

        Assert.Equal(["Filić", "Erić", "Dimić", "Bez", "Cvetić", "Aaković", "Avić"], LastNames(body));
        Assert.Equal(
            ["LZ 1-AA", "LJ 1-AA", "SA 1-AA", "ŠA 1-AA", "ZA 1-AA", null, null],
            Items(body).Select(item => item.GetProperty("currentVehicle") is { ValueKind: JsonValueKind.Object } vehicle
                ? vehicle.GetProperty("plate").GetString()
                : null));
    }

    [Theory]
    [InlineData("status=1", "status")]
    [InlineData("status=active,inactive", "status")]
    [InlineData("status=aktivni", "status")]
    [InlineData("status=active&status=all", "status")]
    [InlineData("assignment=0", "assignment")]
    [InlineData("assignment=sa_vozilom", "assignment")]
    [InlineData("assignment=assigned,unassigned", "assignment")]
    [InlineData("assignment=assigned&assignment=assigned", "assignment")]
    [InlineData("sort=2", "sort")]
    [InlineData("sort=last_name", "sort")]
    [InlineData("sort=plate", "sort")]
    [InlineData("sort=lastName,firstName", "sort")]
    [InlineData("sort=lastName&sort=firstName", "sort")]
    public async Task Unknown_numeric_combined_or_repeated_values_are_a_validation_problem_without_a_list(
        string query,
        string parameter)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        var response = await client.GetAsync("/api/drivers?" + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = await ReadJsonAsync(response);
        Assert.False(body.RootElement.TryGetProperty("items", out _));
        Assert.Equal([parameter], body.RootElement.GetProperty("errors").EnumerateObject().Select(property => property.Name));
    }

    [Theory]
    [InlineData("?status=ALL", new[] { "Avić", "Bez", "Cvetić" })]
    [InlineData("?status=Inactive", new[] { "Bez" })]
    [InlineData("?assignment=ASSIGNED", new[] { "Cvetić" })]
    [InlineData("?assignment=Unassigned", new[] { "Avić" })]
    [InlineData("?sort=FIRSTNAME", new[] { "Cvetić", "Avić" })]
    [InlineData("?sort=vehicleplate", new[] { "Cvetić", "Avić" })]
    [InlineData("?sort=LastName", new[] { "Avić", "Cvetić" })]
    [InlineData("?status=&assignment=&sort=&search=", new[] { "Avić", "Cvetić" })]
    public async Task Listed_names_in_any_case_are_accepted_and_empty_values_count_as_absent(string query, string[] expected)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedDriverAsync(factory, "Zoran", "Avić");
        await SeedDriverAsync(factory, "Bora", "Bez", isActive: false);
        await SeedDriverAsync(factory, "Ana", "Cvetić", vehiclePlate: "BG 253-KL");
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var body = await GetListAsync(client, query);

        Assert.Equal(expected, LastNames(body));
    }

    /// <summary>
    /// Two phone numbers that differ only in their separators, a driver whose only hyphen is in the
    /// last name, and an inactive driver who would match several searches.
    /// </summary>
    private static async Task<AuthenticationWebApplicationFactory> SeedSearchDriversAsync()
    {
        var factory = await CreateFactoryAsync();
        await SeedDriverAsync(factory, "Marko", "Petrović", phoneNumber: "064 123 4567", vehiclePlate: "BG 253-KL");
        await SeedDriverAsync(factory, "Ljubomir", "Šarić", phoneNumber: "064/123-4567");
        await SeedDriverAsync(factory, "Ana", "Stojanović-Radovanović", phoneNumber: "011 1122 33");
        await SeedDriverAsync(factory, "Neaktivni", "Petrović", isActive: false, phoneNumber: "064 123 4567");
        return factory;
    }

    private static async Task<AuthenticationWebApplicationFactory> CreateFactoryAsync()
    {
        var factory = new AuthenticationWebApplicationFactory();
        await factory.InitializeDatabaseAsync();
        return factory;
    }

    // Written directly to the database, so a test can set any state without going through the API.
    private static async Task<Driver> SeedDriverAsync(
        AuthenticationWebApplicationFactory factory,
        string firstName,
        string lastName,
        bool isActive = true,
        string? phoneNumber = null,
        string? note = null,
        int version = 1,
        string? vehiclePlate = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var driver = new Driver
        {
            FirstName = firstName,
            LastName = lastName,
            PhoneNumber = phoneNumber,
            Note = note,
            IsActive = isActive,
            Version = version
        };
        if (!isActive)
        {
            driver.DeactivationReason = "Otišao iz firme.";
            driver.DeactivatedAtUtc = new DateTime(2026, 9, 30, 12, 0, 0, DateTimeKind.Utc);
            driver.DeactivatedByUserId = "admin-id";
            driver.DeactivatedByName = "Petar Jović";
        }

        if (vehiclePlate is not null)
        {
            driver.CurrentVehicle = new Vehicle
            {
                RegistrationPlate = vehiclePlate,
                Make = "Marka",
                Model = "Model",
                StartingMileage = 1000,
                Status = await dbContext.VehicleStatuses.SingleAsync(status => status.Code == VehicleStatusCodes.Available),
                Version = 1
            };
        }

        dbContext.Drivers.Add(driver);
        await dbContext.SaveChangesAsync();
        return driver;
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
        var response = await client.GetAsync("/api/drivers" + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        return await ReadJsonAsync(response);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    private static List<JsonElement> Items(JsonDocument body) =>
        body.RootElement.GetProperty("items").EnumerateArray().ToList();

    private static List<string> LastNames(JsonDocument body) =>
        Items(body).Select(item => item.GetProperty("lastName").GetString()!).ToList();

    private static List<string> FullNames(JsonDocument body) =>
        Items(body)
            .Select(item => $"{item.GetProperty("firstName").GetString()} {item.GetProperty("lastName").GetString()}")
            .ToList();

    private static List<int> Ids(JsonDocument body) =>
        Items(body).Select(item => item.GetProperty("id").GetInt32()).ToList();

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
