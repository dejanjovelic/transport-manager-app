using System.Net;
using System.Text.Json;
using TransportManager.Api.Domain;
using TransportManager.Api.Tests.Infrastructure;
using static TransportManager.Api.Tests.Controllers.ClientTestSupport;

namespace TransportManager.Api.Tests.Controllers;

public sealed class ClientListTests
{
    [Theory]
    [InlineData(UserRoles.Administrator)]
    [InlineData(UserRoles.Operator)]
    [InlineData(UserRoles.Viewer)]
    public async Task Every_role_with_a_normal_session_gets_the_list_and_a_single_client(string role)
    {
        await using var factory = await CreateFactoryAsync();
        var metalac = await SeedClientAsync(factory, "Metalac", "100-123.456", "Šabac", version: 3);
        using var client = await SignInNewUserAsync(factory, role);

        using var list = await GetListAsync(client);
        var single = await client.GetAsync($"/api/clients/{metalac.Id}");

        Assert.Equal(
            ["items", "page", "pageSize", "totalCount", "totalPages"],
            list.RootElement.EnumerateObject().Select(property => property.Name));
        var item = Assert.Single(Items(list));
        // The comparison values stay on the server.
        Assert.Equal(
            ["id", "name", "taxNumber", "city", "isActive", "version"],
            item.EnumerateObject().Select(property => property.Name));
        Assert.Equal(metalac.Id, item.GetProperty("id").GetInt32());
        Assert.Equal("Metalac", item.GetProperty("name").GetString());
        Assert.Equal("100-123.456", item.GetProperty("taxNumber").GetString());
        Assert.Equal("Šabac", item.GetProperty("city").GetString());
        Assert.True(item.GetProperty("isActive").GetBoolean());
        Assert.Equal(3, item.GetProperty("version").GetInt32());
        Assert.Equal(HttpStatusCode.OK, single.StatusCode);
        AssertNoStore(single);
        using var singleBody = await ReadJsonAsync(single);
        Assert.Equal(item.GetRawText(), singleBody.RootElement.GetRawText());
    }

    [Theory]
    [InlineData("/api/clients")]
    [InlineData("/api/clients/1")]
    public async Task Anonymous_gets_an_empty_401_and_a_restricted_session_an_empty_403(string path)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedClientAsync(factory, "Metalac", "1");
        using var anonymous = factory.CreateHttpsClient();
        using var restricted = await SignInNewUserAsync(factory, UserRoles.Administrator, mustChangePassword: true);

        await AssertEmptyAsync(await anonymous.GetAsync(path), HttpStatusCode.Unauthorized);
        await AssertEmptyAsync(await restricted.GetAsync(path), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Unknown_identifier_is_client_not_found_and_a_non_number_is_an_unknown_path()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        await AssertApiErrorAsync(
            await client.GetAsync("/api/clients/999"), HttpStatusCode.NotFound, "CLIENT_NOT_FOUND", "Klijent nije pronađen.");
        await AssertEmptyAsync(await client.GetAsync("/api/clients/abc"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Default_view_has_only_active_clients_in_serbian_alphabetical_order()
    {
        await using var factory = await CreateFactoryAsync();
        // Seeded in an order unrelated to the expected one. Several pairs sort differently in
        // Serbian than letter by letter (Luka < Ljubić, Novak < Njegoš, Dunav < Džep), in the
        // invariant culture (Sava < Šabac), and ordinally (every letter with a caron after Z).
        string[] names =
        [
            "Žitko", "Njegoš", "Šabac Trans", "Ljubić", "Džep", "metalac plus", "Zvezda", "Čačak", "Đura",
            "Novak", "Luka", "Sava", "Dunav", "Cer", "Metalac"
        ];
        for (var index = 0; index < names.Length; index++)
        {
            await SeedClientAsync(factory, names[index], $"{index + 1}");
        }

        var inactive = await SeedClientAsync(factory, "Aaa", "99", isActive: false);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var body = await GetListAsync(client);

        Assert.Equal(
            [
                "Cer", "Čačak", "Dunav", "Džep", "Đura", "Luka", "Ljubić", "Metalac", "metalac plus", "Novak",
                "Njegoš", "Sava", "Šabac Trans", "Zvezda", "Žitko"
            ],
            Names(body));
        AssertPaging(body, page: 1, itemCount: 15, totalCount: 15, totalPages: 1);
        // The inactive client is only left out of the list.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/clients/{inactive.Id}")).StatusCode);
    }

    [Theory]
    [InlineData("name")]
    [InlineData("city")]
    public async Task Clients_that_the_alphabet_treats_as_equal_keep_identifier_order_across_pages(string sort)
    {
        await using var factory = await CreateFactoryAsync();
        // A zero-width space is ignored by culture comparison but makes the stored names different.
        for (var index = 1; index <= 30; index++)
        {
            await SeedClientAsync(factory, "Metalac" + new string('\u200B', 31 - index), $"{index}");
        }

        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var first = await GetListAsync(client, $"?page=1&sort={sort}");
        using var second = await GetListAsync(client, $"?page=2&sort={sort}");

        var ids = Items(first).Concat(Items(second)).Select(item => item.GetProperty("id").GetInt32()).ToList();
        Assert.Equal(30, ids.Distinct().Count());
        Assert.Equal(ids.Order(), ids);
    }

    [Fact]
    public async Task Pages_hold_at_most_25_clients_and_a_page_beyond_the_last_is_empty_with_the_total()
    {
        await using var factory = await CreateFactoryAsync();
        for (var index = 1; index <= 25; index++)
        {
            await SeedClientAsync(factory, $"Klijent {index:00}", $"{index}");
        }

        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);
        using (var full = await GetListAsync(client))
        {
            AssertPaging(full, page: 1, itemCount: 25, totalCount: 25, totalPages: 1);
        }

        await SeedClientAsync(factory, "Klijent 26", "26");

        using var first = await GetListAsync(client, "?page=1");
        using var second = await GetListAsync(client, "?page=2");
        using var beyond = await GetListAsync(client, "?page=3");
        AssertPaging(first, page: 1, itemCount: 25, totalCount: 26, totalPages: 2);
        AssertPaging(second, page: 2, itemCount: 1, totalCount: 26, totalPages: 2);
        Assert.Equal(["Klijent 26"], Names(second));
        AssertPaging(beyond, page: 3, itemCount: 0, totalCount: 26, totalPages: 2);
    }

    [Fact]
    public async Task Empty_list_has_zero_pages()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var body = await GetListAsync(client);

        // Also proves that no client is seeded by the migration.
        AssertPaging(body, page: 1, itemCount: 0, totalCount: 0, totalPages: 0);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public async Task Page_below_1_is_a_field_error(string page)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        var errors = await ReadValidationErrorsAsync(await client.GetAsync($"/api/clients?page={page}"));

        Assert.Equal(["Broj stranice mora biti najmanje 1."], Assert.Single(errors).Value);
    }

    [Fact]
    public async Task Status_filter_lists_active_inactive_or_all_clients_and_defaults_to_active()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedClientAsync(factory, "Aktivan", "1");
        await SeedClientAsync(factory, "Neaktivan", "2", isActive: false);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var byDefault = await GetListAsync(client);
        using var active = await GetListAsync(client, "?status=active");
        using var inactive = await GetListAsync(client, "?status=inactive");
        using var all = await GetListAsync(client, "?status=all");

        Assert.Equal(["Aktivan"], Names(byDefault));
        Assert.Equal(["Aktivan"], Names(active));
        Assert.Equal(["Neaktivan"], Names(inactive));
        Assert.False(Assert.Single(Items(inactive)).GetProperty("isActive").GetBoolean());
        AssertPaging(inactive, page: 1, itemCount: 1, totalCount: 1, totalPages: 1);
        Assert.Equal(["Aktivan", "Neaktivan"], Names(all));
    }

    // Each client is found by the name, the city, or the tax number alone, so a field left out of
    // the search shows.
    [Theory]
    [InlineData("metal", new[] { "Metalac" })]
    [InlineData("  METALAC  ", new[] { "Metalac" })]
    [InlineData("š", new[] { "Koljević", "Šumar" })]
    [InlineData("Š", new[] { "Koljević", "Šumar" })]
    [InlineData("s", new[] { "Sava" })]
    [InlineData("sumar", new string[0])]
    [InlineData("niš", new[] { "Koljević" })]
    [InlineData("nis", new string[0])]
    [InlineData("kol", new[] { "Koljević" })]
    [InlineData("100-123", new[] { "Metalac" })]
    [InlineData("123.4", new[] { "Metalac" })]
    [InlineData("100123", new string[0])]
    [InlineData("atu", new[] { "Šumar" })]
    [InlineData("S\u030Cumar", new[] { "Šumar" })]
    [InlineData("nis\u030C", new[] { "Koljević" })]
    [InlineData("neaktivan", new string[0])]
    public async Task Search_matches_name_city_and_stored_tax_number_with_serbian_casing(string search, string[] expected)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedClientAsync(factory, "Metalac", "100-123.456", "Bor");
        await SeedClientAsync(factory, "Koljević", "200", "Niš");
        await SeedClientAsync(factory, "Šumar", "ATU300", "Bor");
        await SeedClientAsync(factory, "Sava", "400", "Bor");
        await SeedClientAsync(factory, "Neaktivan metalac", "100-123.457", "Niš", isActive: false);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var body = await GetListAsync(client, "?search=" + Uri.EscapeDataString(search));

        Assert.Equal(expected, Names(body));
        AssertPaging(body, page: 1, expected.Length, expected.Length, totalPages: expected.Length == 0 ? 0 : 1);
    }

    [Fact]
    public async Task Search_combines_with_the_status_filter_and_a_blank_search_finds_everything()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedClientAsync(factory, "Metalac", "1");
        await SeedClientAsync(factory, "Metalac Austrija", "2", isActive: false);
        await SeedClientAsync(factory, "Bor Trans", "3");
        await SeedClientAsync(factory, "Cer", "4", isActive: false);
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var active = await GetListAsync(client, "?search=metalac&status=active");
        using var inactive = await GetListAsync(client, "?search=metalac&status=inactive");
        using var all = await GetListAsync(client, "?search=metalac&status=all");
        using var blank = await GetListAsync(client, "?search=%20%20&status=all");

        Assert.Equal(["Metalac"], Names(active));
        Assert.Equal(["Metalac Austrija"], Names(inactive));
        Assert.Equal(["Metalac", "Metalac Austrija"], Names(all));
        Assert.Equal(["Bor Trans", "Cer", "Metalac", "Metalac Austrija"], Names(blank));
    }

    [Fact]
    public async Task City_sort_follows_the_serbian_alphabet_and_breaks_ties_by_name()
    {
        await using var factory = await CreateFactoryAsync();
        // Seeded so that neither the identifier nor the name gives the expected order.
        (string Name, string City)[] clients =
        [
            ("A", "Žabalj"), ("B", "Šabac"), ("C", "Ljubovija"), ("Njegoš", "Bor"), ("D", "Zrenjanin"),
            ("E", "Lučani"), ("F", "Sombor"), ("Novak", "Bor"), ("G", "Čačak"), ("Cer", "Bor")
        ];
        for (var index = 0; index < clients.Length; index++)
        {
            await SeedClientAsync(factory, clients[index].Name, $"{index + 1}", clients[index].City);
        }

        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var body = await GetListAsync(client, "?sort=city");

        Assert.Equal(["Cer", "Novak", "Njegoš", "G", "E", "C", "F", "B", "D", "A"], Names(body));
    }

    [Theory]
    [InlineData("status=1", "status")]
    [InlineData("status=active,inactive", "status")]
    [InlineData("status=aktivni", "status")]
    [InlineData("status=active&status=all", "status")]
    [InlineData("sort=1", "sort")]
    [InlineData("sort=taxNumber", "sort")]
    [InlineData("sort=name,city", "sort")]
    [InlineData("sort=name&sort=name", "sort")]
    public async Task Unknown_numeric_combined_or_repeated_values_are_a_validation_problem(string query, string parameter)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        var response = await client.GetAsync("/api/clients?" + query);

        AssertNoStore(response);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal([parameter], (await ReadValidationErrorsAsync(response)).Keys);
    }

    [Theory]
    [InlineData("?status=ALL", new[] { "Avala", "Bor Trans", "Cer" })]
    [InlineData("?status=Inactive", new[] { "Bor Trans" })]
    [InlineData("?sort=CITY", new[] { "Cer", "Avala" })]
    [InlineData("?sort=Name", new[] { "Avala", "Cer" })]
    [InlineData("?status=&sort=&search=", new[] { "Avala", "Cer" })]
    public async Task Listed_names_in_any_case_are_accepted_and_empty_values_count_as_absent(string query, string[] expected)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedClientAsync(factory, "Avala", "1", "Zrenjanin");
        await SeedClientAsync(factory, "Bor Trans", "2", "Bor", isActive: false);
        await SeedClientAsync(factory, "Cer", "3", "Beograd");
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        using var body = await GetListAsync(client, query);

        Assert.Equal(expected, Names(body));
    }

    private static async Task<JsonDocument> GetListAsync(HttpClient client, string query = "")
    {
        var response = await client.GetAsync("/api/clients" + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        return await ReadJsonAsync(response);
    }

    private static List<JsonElement> Items(JsonDocument body) =>
        body.RootElement.GetProperty("items").EnumerateArray().ToList();

    private static List<string> Names(JsonDocument body) =>
        Items(body).Select(item => item.GetProperty("name").GetString()!).ToList();

    private static void AssertPaging(JsonDocument body, int page, int itemCount, int totalCount, int totalPages)
    {
        Assert.Equal(page, body.RootElement.GetProperty("page").GetInt32());
        Assert.Equal(25, body.RootElement.GetProperty("pageSize").GetInt32());
        Assert.Equal(itemCount, body.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(totalCount, body.RootElement.GetProperty("totalCount").GetInt32());
        Assert.Equal(totalPages, body.RootElement.GetProperty("totalPages").GetInt32());
    }
}
