using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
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

    private static async Task<AuthenticationWebApplicationFactory> CreateFactoryAsync()
    {
        var factory = new AuthenticationWebApplicationFactory();
        await factory.InitializeDatabaseAsync();
        return factory;
    }

    // Written directly: this slice has no endpoint that creates or deactivates a driver.
    private static async Task<Driver> SeedDriverAsync(
        AuthenticationWebApplicationFactory factory,
        string firstName,
        string lastName,
        bool isActive = true,
        string? phoneNumber = null,
        string? note = null,
        int version = 1)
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
