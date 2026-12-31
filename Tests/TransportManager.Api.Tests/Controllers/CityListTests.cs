using System.Net;
using System.Text.Json;
using TransportManager.Api.Domain;
using static TransportManager.Api.Tests.Controllers.CityTestSupport;
using static TransportManager.Api.Tests.Controllers.ClientTestSupport;

namespace TransportManager.Api.Tests.Controllers;

public sealed class CityListTests
{
    [Theory]
    [InlineData(UserRoles.Administrator)]
    [InlineData(UserRoles.Operator)]
    [InlineData(UserRoles.Viewer)]
    public async Task Every_role_with_a_normal_session_gets_the_list_and_a_single_city(string role)
    {
        await using var factory = await CreateFactoryAsync();
        var prague = await SeedCityAsync(factory, "Prag", "110 00", "CZ", version: 3);
        using var client = await SignInNewUserAsync(factory, role);

        using var list = await GetListAsync(client);
        var single = await client.GetAsync($"/api/cities/{prague.Id}");

        Assert.Equal(
            ["items", "page", "pageSize", "totalCount", "totalPages"],
            list.RootElement.EnumerateObject().Select(property => property.Name));
        var item = Assert.Single(Items(list));
        // The comparison values stay on the server.
        Assert.Equal(
            ["id", "name", "postalCode", "country", "isActive", "version"],
            item.EnumerateObject().Select(property => property.Name));
        Assert.Equal(prague.Id, item.GetProperty("id").GetInt32());
        Assert.Equal("Prag", item.GetProperty("name").GetString());
        Assert.Equal("110 00", item.GetProperty("postalCode").GetString());
        var country = item.GetProperty("country");
        Assert.Equal(["id", "name", "code"], country.EnumerateObject().Select(property => property.Name));
        Assert.Equal(prague.CountryId, country.GetProperty("id").GetInt32());
        Assert.Equal("Češka", country.GetProperty("name").GetString());
        Assert.Equal("CZ", country.GetProperty("code").GetString());
        Assert.True(item.GetProperty("isActive").GetBoolean());
        Assert.Equal(3, item.GetProperty("version").GetInt32());
        Assert.Equal(HttpStatusCode.OK, single.StatusCode);
        AssertNoStore(single);
        using var singleBody = await ReadJsonAsync(single);
        Assert.Equal(item.GetRawText(), singleBody.RootElement.GetRawText());
    }

    [Theory]
    [InlineData("/api/cities")]
    [InlineData("/api/cities/1")]
    public async Task Anonymous_gets_an_empty_401_and_a_restricted_session_an_empty_403(string path)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedCityAsync(factory, "Bor", "19210");
        using var anonymous = factory.CreateHttpsClient();
        using var restricted = await SignInNewUserAsync(factory, UserRoles.Administrator, mustChangePassword: true);

        await AssertEmptyAsync(await anonymous.GetAsync(path), HttpStatusCode.Unauthorized);
        await AssertEmptyAsync(await restricted.GetAsync(path), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Unknown_identifier_is_city_not_found_and_a_non_number_is_an_unknown_path()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        await AssertApiErrorAsync(
            await client.GetAsync("/api/cities/999"), HttpStatusCode.NotFound, "CITY_NOT_FOUND", "Grad nije pronađen.");
        await AssertEmptyAsync(await client.GetAsync("/api/cities/abc"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task List_has_only_active_cities_in_serbian_alphabetical_order()
    {
        await using var factory = await CreateFactoryAsync();
        // Seeded in an order unrelated to the expected one. Several pairs sort differently in
        // Serbian than letter by letter (Lučani < Ljig, Novi Sad < Njeguševo), in the invariant
        // culture (Subotica < Šabac), and ordinally (every letter with a caron after Z).
        string[] names =
        [
            "Žabalj", "Njeguševo", "Šabac", "Ljig", "Zrenjanin", "Čačak", "Novi Sad", "Lučani", "Subotica", "Cerak", "Bor"
        ];
        foreach (var name in names)
        {
            await SeedCityAsync(factory, name, "1");
        }

        var inactive = await SeedCityAsync(factory, "Ada", "2", isActive: false);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var body = await GetListAsync(client);

        Assert.Equal(
            [
                "Bor", "Cerak", "Čačak", "Lučani", "Ljig", "Novi Sad", "Njeguševo", "Subotica", "Šabac", "Zrenjanin", "Žabalj"
            ],
            Names(body));
        AssertPaging(body, page: 1, itemCount: 11, totalCount: 11, totalPages: 1);
        // The inactive city is only left out of the list.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/cities/{inactive.Id}")).StatusCode);
    }

    [Fact]
    public async Task Cities_with_the_same_name_keep_identifier_order_across_pages()
    {
        await using var factory = await CreateFactoryAsync();
        // The tie-breaker itself is proved in CityServiceTests, which controls the order of the reads.
        for (var index = 1; index <= 30; index++)
        {
            await SeedCityAsync(factory, "Bor", $"{100 - index}");
        }

        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var first = await GetListAsync(client, "?page=1");
        using var second = await GetListAsync(client, "?page=2");

        var ids = Items(first).Concat(Items(second)).Select(item => item.GetProperty("id").GetInt32()).ToList();
        Assert.Equal(30, ids.Distinct().Count());
        Assert.Equal(ids.Order(), ids);
    }

    [Fact]
    public async Task Pages_hold_at_most_25_cities_and_a_page_beyond_the_last_is_empty_with_the_total()
    {
        await using var factory = await CreateFactoryAsync();
        for (var index = 1; index <= 25; index++)
        {
            await SeedCityAsync(factory, $"Grad {index:00}", "1");
        }

        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);
        using (var full = await GetListAsync(client))
        {
            AssertPaging(full, page: 1, itemCount: 25, totalCount: 25, totalPages: 1);
        }

        await SeedCityAsync(factory, "Grad 26", "1");

        using var first = await GetListAsync(client, "?page=1");
        using var second = await GetListAsync(client, "?page=2");
        using var beyond = await GetListAsync(client, "?page=3");
        AssertPaging(first, page: 1, itemCount: 25, totalCount: 26, totalPages: 2);
        AssertPaging(second, page: 2, itemCount: 1, totalCount: 26, totalPages: 2);
        Assert.Equal(["Grad 26"], Names(second));
        AssertPaging(beyond, page: 3, itemCount: 0, totalCount: 26, totalPages: 2);
    }

    [Fact]
    public async Task Empty_list_has_zero_pages()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var body = await GetListAsync(client);

        // Also proves that neither the migration nor the seed adds a city.
        AssertPaging(body, page: 1, itemCount: 0, totalCount: 0, totalPages: 0);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public async Task Page_below_1_is_a_field_error(string page)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        var errors = await ReadValidationErrorsAsync(await client.GetAsync($"/api/cities?page={page}"));

        Assert.Equal(["Broj stranice mora biti najmanje 1."], Assert.Single(errors).Value);
    }

    private static async Task<JsonDocument> GetListAsync(HttpClient client, string query = "")
    {
        var response = await client.GetAsync("/api/cities" + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        return await ReadJsonAsync(response);
    }

    private static List<JsonElement> Items(JsonDocument body) =>
        body.RootElement.GetProperty("items").EnumerateArray().ToList();

    private static List<string?> Names(JsonDocument body) =>
        Items(body).Select(item => item.GetProperty("name").GetString()).ToList();

    private static void AssertPaging(JsonDocument body, int page, int itemCount, int totalCount, int totalPages)
    {
        var root = body.RootElement;
        Assert.Equal(itemCount, root.GetProperty("items").GetArrayLength());
        Assert.Equal(page, root.GetProperty("page").GetInt32());
        Assert.Equal(25, root.GetProperty("pageSize").GetInt32());
        Assert.Equal(totalCount, root.GetProperty("totalCount").GetInt32());
        Assert.Equal(totalPages, root.GetProperty("totalPages").GetInt32());
    }
}
