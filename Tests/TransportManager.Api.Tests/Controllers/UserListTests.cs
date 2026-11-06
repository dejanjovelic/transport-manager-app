using System.Net;
using System.Security.Claims;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Startup;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Controllers;

public sealed class UserListTests
{
    private const string Password = "Privremena1!";
    private const string AdminUsername = "admin";
    private const string AdminLastName = "Administratorović";

    public enum RejectedCaller
    {
        Anonymous,
        RestrictedAdministrator,
        Operator,
        Viewer,
        AdministratorWithSecondRole
    }

    [Fact]
    public async Task Administrator_gets_active_accounts_in_serbian_alphabetical_order_with_username_tie_breaker()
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
            await SeedUserAsync(factory, "u-" + Guid.NewGuid().ToString("N")[..8], lastName, [UserRoles.Operator]);
        }

        // Same last name: the username decides.
        await SeedUserAsync(factory, "petrovic2", "Petrović", [UserRoles.Viewer]);
        await SeedUserAsync(factory, "petrovic1", "Petrović", [UserRoles.Viewer]);
        await SeedUserAsync(factory, "neaktivan", "Aaković", [UserRoles.Operator], isActive: false);
        using var client = await SignInAdministratorAsync(factory);

        var response = await client.GetAsync("/api/users");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        using var body = await ReadJsonAsync(response);
        var items = body.RootElement.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(
            [
                AdminLastName, "Cvetić", "Čolić", "Ćirić", "Dimić", "Dubić", "Dzinić", "Džajić", "Đorđević",
                "Lukić", "Ljubić", "Nikolić", "Novak", "Njegoš", "Petrović", "Petrović", "Sarić", "Šarić",
                "Zarić", "Žarić"
            ],
            items.Select(item => item.GetProperty("lastName").GetString()));
        var petrovic = items.Where(item => item.GetProperty("lastName").GetString() == "Petrović").ToList();
        Assert.Equal(["petrovic1", "petrovic2"], petrovic.Select(item => item.GetProperty("username").GetString()));
        Assert.All(items, item => Assert.True(item.GetProperty("isActive").GetBoolean()));
        Assert.Equal(1, body.RootElement.GetProperty("page").GetInt32());
        Assert.Equal(25, body.RootElement.GetProperty("pageSize").GetInt32());
        Assert.Equal(20, body.RootElement.GetProperty("totalCount").GetInt32());
        Assert.Equal(1, body.RootElement.GetProperty("totalPages").GetInt32());
        Assert.Equal(20, body.RootElement.GetProperty("activeAccountCount").GetInt32());
    }

    [Fact]
    public async Task Pages_hold_at_most_25_rows_and_a_page_beyond_the_last_is_empty()
    {
        await using var factory = await CreateFactoryAsync();
        // With the administrator ("Administratorović"), 25 active accounts sort first by name.
        for (var index = 1; index <= 24; index++)
        {
            await SeedUserAsync(factory, $"korisnik{index:00}", $"Prezime{index:00}", [UserRoles.Operator]);
        }

        await SeedUserAsync(factory, "neaktivan", "Prezime00", [UserRoles.Operator], isActive: false);
        using var client = await SignInAdministratorAsync(factory);

        using (var exactlyOnePage = await GetListAsync(client, "?page=1"))
        {
            AssertPaging(exactlyOnePage, page: 1, itemCount: 25, totalCount: 25, totalPages: 1);
        }

        using (var secondOfOne = await GetListAsync(client, "?page=2"))
        {
            AssertPaging(secondOfOne, page: 2, itemCount: 0, totalCount: 25, totalPages: 1);
        }

        await SeedUserAsync(factory, "korisnik25", "Prezime25", [UserRoles.Operator]);

        using (var first = await GetListAsync(client, "?page=1"))
        {
            AssertPaging(first, page: 1, itemCount: 25, totalCount: 26, totalPages: 2);
        }

        using (var second = await GetListAsync(client, "?page=2"))
        {
            AssertPaging(second, page: 2, itemCount: 1, totalCount: 26, totalPages: 2);
            Assert.Equal(
                "korisnik25",
                Assert.Single(second.RootElement.GetProperty("items").EnumerateArray()).GetProperty("username").GetString());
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

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public async Task Page_below_one_is_a_validation_problem_without_a_list(string page)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);

        var response = await client.GetAsync($"/api/users?page={page}");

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
    public async Task Active_account_count_includes_every_active_account_whatever_its_roles()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedUserAsync(factory, "operater", "Operatorović", [UserRoles.Operator]);
        await SeedUserAsync(factory, "bezuloge", "Bezulogić", []);
        await SeedUserAsync(factory, "dveuloge", "Dvoulogić", [UserRoles.Operator, UserRoles.Viewer]);
        await SeedUserAsync(factory, "neaktivan", "Neaktivić", [UserRoles.Viewer], isActive: false);
        using var client = await SignInAdministratorAsync(factory);

        using var body = await GetListAsync(client, string.Empty);

        Assert.Equal(4, body.RootElement.GetProperty("activeAccountCount").GetInt32());
        Assert.Equal(4, body.RootElement.GetProperty("totalCount").GetInt32());
        var roles = body.RootElement.GetProperty("items").EnumerateArray().ToDictionary(
            item => item.GetProperty("username").GetString()!,
            item => item.GetProperty("role").ValueKind == JsonValueKind.Null
                ? null
                : item.GetProperty("role").GetString());
        Assert.Equal(UserRoles.Administrator, roles[AdminUsername]);
        Assert.Equal(UserRoles.Operator, roles["operater"]);
        // No role and several roles are both reported as no single role (Neispravna uloga).
        Assert.Null(roles["bezuloge"]);
        Assert.Null(roles["dveuloge"]);
        Assert.False(roles.ContainsKey("neaktivan"));
    }

    [Theory]
    [InlineData(RejectedCaller.Anonymous, HttpStatusCode.Unauthorized)]
    [InlineData(RejectedCaller.RestrictedAdministrator, HttpStatusCode.Forbidden)]
    [InlineData(RejectedCaller.Operator, HttpStatusCode.Forbidden)]
    [InlineData(RejectedCaller.Viewer, HttpStatusCode.Forbidden)]
    [InlineData(RejectedCaller.AdministratorWithSecondRole, HttpStatusCode.Forbidden)]
    public async Task Callers_other_than_a_normal_single_role_administrator_are_rejected_with_an_empty_body(
        RejectedCaller caller,
        HttpStatusCode expected)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = factory.CreateHttpsClient();
        switch (caller)
        {
            case RejectedCaller.RestrictedAdministrator:
                await SeedUserAsync(factory, "privremeni", "Privremenić", [UserRoles.Administrator], mustChangePassword: true);
                await SignInAsync(client, "privremeni");
                break;
            case RejectedCaller.Operator:
                await SeedUserAsync(factory, "operater", "Operatorović", [UserRoles.Operator]);
                await SignInAsync(client, "operater");
                break;
            case RejectedCaller.Viewer:
                await SeedUserAsync(factory, "posmatrac", "Posmatrić", [UserRoles.Viewer]);
                await SignInAsync(client, "posmatrac");
                break;
            case RejectedCaller.AdministratorWithSecondRole:
                // Sign-in refuses an account with several roles, so the role is added to a
                // signed-in administrator; the session then carries both role claims.
                await SignInAsync(client, AdminUsername);
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/users")).StatusCode);
                await ChangeRolesAsync(factory, AdminUsername, add: UserRoles.Operator);
                break;
        }

        var response = await client.GetAsync("/api/users");

        Assert.Equal(expected, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        AssertNoStore(response);
    }

    // The HTTP case above gets its role claims in GetRolesAsync order, which follows the random
    // role ids; this evaluates the registered policy with both claim orders deterministically.
    [Theory]
    [InlineData(UserRoles.Administrator, UserRoles.Operator)]
    [InlineData(UserRoles.Operator, UserRoles.Administrator)]
    [InlineData(UserRoles.Administrator, UserRoles.Viewer)]
    [InlineData(UserRoles.Viewer, UserRoles.Administrator)]
    public async Task Administrator_policy_rejects_a_second_role_claim_in_either_order(
        string firstRole,
        string secondRole)
    {
        await using var factory = new AuthenticationWebApplicationFactory();
        var authorization = factory.Services.GetRequiredService<IAuthorizationService>();

        var single = await authorization.AuthorizeAsync(
            CreatePrincipal(UserRoles.Administrator), AuthenticationPolicies.Administrator);
        var several = await authorization.AuthorizeAsync(
            CreatePrincipal(firstRole, secondRole), AuthenticationPolicies.Administrator);

        Assert.True(single.Succeeded);
        Assert.False(several.Succeeded);
    }

    [Fact]
    public async Task Demoted_administrator_is_rejected_on_the_next_request()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/users")).StatusCode);

        await ChangeRolesAsync(factory, AdminUsername, add: UserRoles.Operator, remove: UserRoles.Administrator);
        var response = await client.GetAsync("/api/users");

        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
    }

    // The web host's service clock is the system clock (only the cookie uses the factory's
    // MutableTimeProvider), so exact lockout boundaries are tested in UserManagementServiceTests.
    [Fact]
    public async Task Rows_carry_the_running_lockout_and_pending_password_change_flags()
    {
        await using var factory = await CreateFactoryAsync();
        var now = DateTimeOffset.UtcNow;
        await SeedUserAsync(factory, "istekao", "Prvić", [UserRoles.Operator], lockoutEnd: now.AddHours(-1));
        await SeedUserAsync(factory, "zakljucan", "Drugić", [UserRoles.Operator], lockoutEnd: now.AddHours(1));
        await SeedUserAsync(factory, "promena", "Trećić", [UserRoles.Operator], mustChangePassword: true);
        using var client = await SignInAdministratorAsync(factory);

        using var body = await GetListAsync(client, string.Empty);

        var locked = Flags(body, "isLockedOut");
        Assert.False(locked["istekao"]);
        Assert.True(locked["zakljucan"]);
        Assert.False(locked["promena"]);
        Assert.False(locked[AdminUsername]);
        var mustChange = Flags(body, "mustChangePassword");
        Assert.True(mustChange["promena"]);
        Assert.All(mustChange.Where(entry => entry.Key != "promena"), entry => Assert.False(entry.Value));
    }

    [Fact]
    public async Task Rows_contain_only_the_listed_fields_and_no_secret_or_last_sign_in_value()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedUserAsync(
            factory, "kontakt", "Kontaktić", [UserRoles.Viewer], email: "kontakt@example.com", phoneNumber: "011 123 456");
        using var client = await SignInAdministratorAsync(factory);

        var response = await client.GetAsync("/api/users");
        var text = await response.Content.ReadAsStringAsync();
        using var body = JsonDocument.Parse(text);

        Assert.Equal(
            ["items", "page", "pageSize", "totalCount", "totalPages", "activeAccountCount"],
            body.RootElement.EnumerateObject().Select(property => property.Name));
        var row = body.RootElement.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("username").GetString() == "kontakt");
        Assert.Equal(
            [
                "id", "username", "firstName", "lastName", "role", "isActive", "email", "phoneNumber",
                "isLockedOut", "mustChangePassword"
            ],
            row.EnumerateObject().Select(property => property.Name));
        Assert.Equal("kontakt@example.com", row.GetProperty("email").GetString());
        Assert.Equal("011 123 456", row.GetProperty("phoneNumber").GetString());
        Assert.Equal(UserRoles.Viewer, row.GetProperty("role").GetString());

        var stored = await FindUserAsync(factory, "kontakt");
        Assert.Equal(stored.Id, row.GetProperty("id").GetString());
        Assert.DoesNotContain(stored.PasswordHash!, text, StringComparison.Ordinal);
        Assert.DoesNotContain(stored.SecurityStamp!, text, StringComparison.Ordinal);
        Assert.DoesNotContain(stored.ConcurrencyStamp!, text, StringComparison.Ordinal);
        Assert.DoesNotContain("passwordHash", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityStamp", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("lastSignIn", text, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("", new[] { AdminUsername, "aktivan" })]
    [InlineData("?status=active", new[] { AdminUsername, "aktivan" })]
    [InlineData("?status=ACTIVE", new[] { AdminUsername, "aktivan" })]
    [InlineData("?status=", new[] { AdminUsername, "aktivan" })]
    [InlineData("?status=inactive", new[] { "neaktivan" })]
    [InlineData("?status=all", new[] { AdminUsername, "aktivan", "neaktivan" })]
    public async Task Status_filter_lists_active_inactive_or_all_accounts_and_defaults_to_active(
        string query,
        string[] expected)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedUserAsync(factory, "aktivan", "Aktivić", [UserRoles.Operator]);
        await SeedUserAsync(factory, "neaktivan", "Neaktivić", [UserRoles.Operator], isActive: false);
        using var client = await SignInAdministratorAsync(factory);

        using var body = await GetListAsync(client, query);

        Assert.Equal(expected, Usernames(body));
        Assert.Equal(expected.Length, body.RootElement.GetProperty("totalCount").GetInt32());
        Assert.Equal(2, body.RootElement.GetProperty("activeAccountCount").GetInt32());
    }

    [Fact]
    public async Task Role_filter_lists_only_accounts_whose_only_role_is_the_selected_role()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedUserAsync(factory, "operater", "Operatorović", [UserRoles.Operator]);
        await SeedUserAsync(factory, "posmatrac", "Posmatrić", [UserRoles.Viewer]);
        await SeedUserAsync(factory, "bezuloge", "Bezulogić", []);
        await SeedUserAsync(factory, "dveuloge", "Dvoulogić", [UserRoles.Operator, UserRoles.Viewer]);
        await SeedUserAsync(factory, "adminoperater", "Dvostrukić", [UserRoles.Administrator, UserRoles.Operator]);
        await SeedUserAsync(factory, "neaktivanoperater", "Neaktivić", [UserRoles.Operator], isActive: false);
        using var client = await SignInAdministratorAsync(factory);

        async Task AssertUsernamesAsync(string query, params string[] expected)
        {
            using var body = await GetListAsync(client, query);
            Assert.Equal(expected.Order(StringComparer.Ordinal), Usernames(body).Order(StringComparer.Ordinal));
            Assert.Equal(expected.Length, body.RootElement.GetProperty("totalCount").GetInt32());
        }

        // Accounts with no role or several roles (Neispravna uloga) match no role filter.
        await AssertUsernamesAsync("?role=Administrator", AdminUsername);
        await AssertUsernamesAsync("?role=Operator", "operater");
        await AssertUsernamesAsync("?role=operator", "operater");
        await AssertUsernamesAsync("?role=Viewer", "posmatrac");
        await AssertUsernamesAsync("?role=Operator&status=inactive", "neaktivanoperater");
        await AssertUsernamesAsync("?role=Operator&status=all", "operater", "neaktivanoperater");

        // Without a role filter they are listed like any other account.
        string[] everyActive = [AdminUsername, "operater", "posmatrac", "bezuloge", "dveuloge", "adminoperater"];
        await AssertUsernamesAsync(string.Empty, everyActive);
        await AssertUsernamesAsync("?role=", everyActive);
    }

    [Theory]
    [InlineData("status=1", "status")]
    [InlineData("status=7", "status")]
    [InlineData("status=-1", "status")]
    [InlineData("status=active,inactive", "status")]
    [InlineData("status=aktivni", "status")]
    [InlineData("status=active&status=all", "status")]
    [InlineData("role=0", "role")]
    [InlineData("role=7", "role")]
    [InlineData("role=Admin", "role")]
    [InlineData("role=Administrator,Operator", "role")]
    [InlineData("role=Viewer&role=Viewer", "role")]
    [InlineData("sort=2", "sort")]
    [InlineData("sort=last_name", "sort")]
    [InlineData("sort=lastName,username", "sort")]
    [InlineData("sort=lastName&sort=username", "sort")]
    public async Task Unknown_numeric_combined_or_repeated_values_are_a_validation_problem_without_a_list(
        string query,
        string parameter)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);

        var response = await client.GetAsync("/api/users?" + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = await ReadJsonAsync(response);
        Assert.False(body.RootElement.TryGetProperty("items", out _));
        Assert.Equal([parameter], body.RootElement.GetProperty("errors").EnumerateObject().Select(property => property.Name));
    }

    [Theory]
    [InlineData("?sort=lastname")]
    [InlineData("?sort=LASTNAME")]
    [InlineData("?sort=firstname")]
    [InlineData("?sort=USERNAME")]
    [InlineData("?status=All")]
    [InlineData("?role=VIEWER")]
    [InlineData("?status=&role=&sort=&search=")]
    public async Task Defined_names_in_any_case_and_empty_values_are_accepted(string query)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInAdministratorAsync(factory);

        using var body = await GetListAsync(client, query);

        Assert.True(body.RootElement.TryGetProperty("items", out _));
    }

    // Default status is active, so "u8" (inactive) appears only with status=all. Several cases
    // differ between Serbian casing and sr-Latn-RS collation, which treats dž, lj and nj as
    // indivisible letters: Kol, l, n, d and Mlad find a name only when a match may end or start
    // inside one of them.
    [Theory]
    [InlineData("š", new[] { "u2", "u5" })]
    [InlineData("Š", new[] { "u2", "u5" })]
    [InlineData("šar", new[] { "u2" })]
    [InlineData("ŠARIĆ", new[] { "u2" })]
    [InlineData("s", new[] { AdminUsername, "u1" })]
    [InlineData("sar", new[] { "u1" })]
    [InlineData("Kol", new[] { "u3" })]
    [InlineData("l", new[] { "u3", "u4", "u7" })]
    [InlineData("n", new[] { AdminUsername, "u1", "u2", "u5", "u6", "u7" })]
    [InlineData("d", new[] { AdminUsername, "u6", "u7" })]
    [InlineData("Mlad", new[] { "u7" })]
    [InlineData("lj", new[] { "u3", "u4" })]
    [InlineData("pera", new[] { "u5" })]
    [InlineData("U3", new[] { "u3" })]
    [InlineData("  šar  ", new[] { "u2" })]
    [InlineData("xyz", new string[0])]
    public async Task Search_matches_username_first_or_last_name_with_serbian_case_but_not_ignoring_diacritics(
        string search,
        string[] expected)
    {
        await using var factory = await CreateFactoryAsync();
        await SeedSearchUsersAsync(factory);
        using var client = await SignInAdministratorAsync(factory);

        using var body = await GetListAsync(client, "?search=" + Uri.EscapeDataString(search));

        Assert.Equal(expected.Order(StringComparer.Ordinal), Usernames(body).Order(StringComparer.Ordinal));
        Assert.Equal(expected.Length, body.RootElement.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task Search_combines_with_the_status_filter_and_blank_search_lists_everything()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedSearchUsersAsync(factory);
        using var client = await SignInAdministratorAsync(factory);

        using (var active = await GetListAsync(client, "?search=šar"))
        {
            Assert.Equal(["u2"], Usernames(active));
        }

        using (var all = await GetListAsync(client, "?search=šar&status=all"))
        {
            Assert.Equal(["u2", "u8"], Usernames(all).Order(StringComparer.Ordinal));
        }

        using (var blank = await GetListAsync(client, "?search=%20%20"))
        {
            Assert.Equal(8, blank.RootElement.GetProperty("totalCount").GetInt32());
        }
    }

    // Only status, role and sort reject a repeated parameter; search and page use the first value
    // (confirmed by the user on 2026-11-06, Slice 03 Review 1).
    [Fact]
    public async Task Repeated_search_and_page_use_the_first_value()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedSearchUsersAsync(factory);
        using var client = await SignInAdministratorAsync(factory);

        using (var first = await GetListAsync(client, "?search=" + Uri.EscapeDataString("šar") + "&search=xyz"))
        {
            Assert.Equal(["u2"], Usernames(first));
        }

        using (var reversed = await GetListAsync(client, "?search=xyz&search=" + Uri.EscapeDataString("šar")))
        {
            Assert.Empty(Usernames(reversed));
        }

        using (var page = await GetListAsync(client, "?page=2&page=1"))
        {
            Assert.Equal(2, page.RootElement.GetProperty("page").GetInt32());
            Assert.Empty(Usernames(page));
        }
    }

    public static TheoryData<string, string[], string[]> SortCases => new()
    {
        {
            // Serbian: C < Č < Ć < D < Dz < Dž < Đ, L < Lj, N < Nj, S < Š, Z < Ž. InvariantCulture
            // puts Ljubić before Lukić, Njegoš before Novak, Ćirić before Čolić, and Džajić before
            // Dzinić; Ordinal also puts every letter with a diacritic after Z.
            "lastName",
            [
                "Žarić", "Njegoš", "Ljubić", "Džajić", "Ćirić", "Zarić", "Novak", "Lukić", "Dzinić", "Čolić",
                "Šarić", "Đorđević", "Cvetić", "Sarić", "Dimić", "Nikolić"
            ],
            [
                "Cvetić", "Čolić", "Ćirić", "Dimić", "Dzinić", "Džajić", "Đorđević", "Lukić", "Ljubić",
                "Nikolić", "Novak", "Njegoš", "Petrović", "Petrović", "Sarić", "Šarić", "Zarić", "Žarić"
            ]
        },
        {
            "firstName",
            [
                "Žarko", "Njegoslav", "Ljubomir", "Džemal", "Ćamil", "Zoran", "Novak", "Luka", "Dzenis", "Čedomir",
                "Šime", "Đorđe", "Cvijetin", "Sava", "Dimitrije", "Nikola"
            ],
            [
                "Cvijetin", "Čedomir", "Ćamil", "Dimitrije", "Dzenis", "Džemal", "Đorđe", "Luka", "Ljubomir",
                "Nikola", "Novak", "Njegoslav", "Petrović", "Petrović", "Sava", "Šime", "Zoran", "Žarko"
            ]
        },
        {
            // Usernames are ASCII, but lj and nj are still Serbian letters: InvariantCulture and
            // Ordinal put ljubic before lukic and njegos before novak; Ordinal also puts Bojan
            // before ana.
            "username",
            ["zoran", "njegos", "ljubic", "novak", "Bojan", "lukic", "nikola", "ana", "lazar", "zarko", "dimic"],
            ["ana", "Bojan", "dimic", "lazar", "lukic", "ljubic", "nikola", "novak", "njegos", "zarko", "zoran"]
        }
    };

    [Theory]
    [MemberData(nameof(SortCases))]
    public async Task Each_sort_key_follows_the_serbian_alphabet_with_username_as_the_tie_breaker(
        string sort,
        string[] seeded,
        string[] expected)
    {
        await using var factory = await CreateFactoryAsync();
        var index = 0;
        foreach (var value in seeded)
        {
            index++;
            switch (sort)
            {
                case "lastName":
                    await SeedUserAsync(factory, $"s{index:00}", value, [UserRoles.Operator]);
                    break;
                case "firstName":
                    await SeedUserAsync(factory, $"s{index:00}", "Prezime", [UserRoles.Operator], firstName: value);
                    break;
                default:
                    await SeedUserAsync(factory, value, "Prezime", [UserRoles.Operator]);
                    break;
            }
        }

        if (sort != "username")
        {
            // Equal sort values: the username decides, in Serbian order (lukic before ljubic).
            await SeedTieAsync(factory, sort, "ljubic");
            await SeedTieAsync(factory, sort, "lukic");
        }

        using var client = await SignInAdministratorAsync(factory);

        // The role filter keeps the administrator out of the compared rows.
        using var body = await GetListAsync(client, $"?role=Operator&sort={sort}");

        var items = body.RootElement.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(expected, items.Select(item => item.GetProperty(sort).GetString()));
        if (sort != "username")
        {
            var tied = items.Where(item => item.GetProperty(sort).GetString() == "Petrović").ToList();
            Assert.Equal(["lukic", "ljubic"], tied.Select(item => item.GetProperty("username").GetString()));
        }
    }

    [Fact]
    public async Task Totals_and_pages_follow_the_filters_while_the_active_count_does_not()
    {
        await using var factory = await CreateFactoryAsync();
        for (var index = 1; index <= 30; index++)
        {
            await SeedUserAsync(factory, $"operater{index:00}", $"Operatorović{index:00}", [UserRoles.Operator]);
        }

        for (var index = 1; index <= 5; index++)
        {
            await SeedUserAsync(factory, $"posmatrac{index}", $"Posmatrić{index}", [UserRoles.Viewer]);
        }

        for (var index = 1; index <= 3; index++)
        {
            await SeedUserAsync(factory, $"neaktivan{index}", $"Neaktivić{index}", [UserRoles.Operator], isActive: false);
        }

        using var client = await SignInAdministratorAsync(factory);
        // The administrator, 30 operators and 5 viewers are active.
        const int active = 36;

        async Task AssertTotalsAsync(string query, int page, int itemCount, int totalCount, int totalPages)
        {
            using var body = await GetListAsync(client, query);
            Assert.Equal(page, body.RootElement.GetProperty("page").GetInt32());
            Assert.Equal(itemCount, body.RootElement.GetProperty("items").GetArrayLength());
            Assert.Equal(totalCount, body.RootElement.GetProperty("totalCount").GetInt32());
            Assert.Equal(totalPages, body.RootElement.GetProperty("totalPages").GetInt32());
            Assert.Equal(active, body.RootElement.GetProperty("activeAccountCount").GetInt32());
        }

        await AssertTotalsAsync("?role=Operator", 1, 25, 30, 2);
        await AssertTotalsAsync("?role=Operator&page=2", 2, 5, 30, 2);
        await AssertTotalsAsync("?role=Operator&status=all&page=2", 2, 8, 33, 2);
        await AssertTotalsAsync("?role=Viewer", 1, 5, 5, 1);
        await AssertTotalsAsync("?status=inactive", 1, 3, 3, 1);
        await AssertTotalsAsync("?status=all&page=2", 2, 14, 39, 2);
        await AssertTotalsAsync("?search=posmatr", 1, 5, 5, 1);
        await AssertTotalsAsync("?search=nikoga", 1, 0, 0, 0);
    }

    private static async Task SeedSearchUsersAsync(AuthenticationWebApplicationFactory factory)
    {
        // Usernames contain no letter that any case searches for except "U3".
        await SeedUserAsync(factory, "u1", "Sarić", [UserRoles.Operator], firstName: "Ana");
        await SeedUserAsync(factory, "u2", "Šarić", [UserRoles.Operator], firstName: "Ivan");
        // Each name below contains its letter only inside lj, nj or dž.
        await SeedUserAsync(factory, "u3", "Koljević", [UserRoles.Operator], firstName: "Marko");
        await SeedUserAsync(factory, "u4", "Ljubić", [UserRoles.Operator], firstName: "Petar");
        await SeedUserAsync(factory, "u5", "Njegoš", [UserRoles.Operator], firstName: "Pera");
        await SeedUserAsync(factory, "u6", "Džamić", [UserRoles.Operator], firstName: "Zoran");
        await SeedUserAsync(factory, "u7", "Mladženović", [UserRoles.Operator], firstName: "Mila");
        await SeedUserAsync(factory, "u8", "Šaranović", [UserRoles.Operator], isActive: false, firstName: "Ana");
    }

    private static Task SeedTieAsync(AuthenticationWebApplicationFactory factory, string sort, string username) =>
        sort == "lastName"
            ? SeedUserAsync(factory, username, "Petrović", [UserRoles.Operator])
            : SeedUserAsync(factory, username, "Prezime", [UserRoles.Operator], firstName: "Petrović");

    private static ClaimsPrincipal CreatePrincipal(params string[] roles)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, AdminUsername),
            new(AuthenticationClaimTypes.RequiresPasswordChange, bool.FalseString)
        };
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "Test"));
    }

    private static async Task<AuthenticationWebApplicationFactory> CreateFactoryAsync()
    {
        var factory = new AuthenticationWebApplicationFactory();
        await factory.InitializeDatabaseAsync();
        await SeedUserAsync(factory, AdminUsername, AdminLastName, [UserRoles.Administrator]);
        return factory;
    }

    private static async Task SeedUserAsync(
        AuthenticationWebApplicationFactory factory,
        string username,
        string lastName,
        string[] roles,
        bool isActive = true,
        bool mustChangePassword = false,
        DateTimeOffset? lockoutEnd = null,
        string? email = null,
        string? phoneNumber = null,
        string firstName = "Ime")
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
            Email = email,
            PhoneNumber = phoneNumber,
            IsActive = isActive,
            MustChangePassword = mustChangePassword
        };
        Assert.True((await userManager.CreateAsync(user, Password)).Succeeded);
        foreach (var role in roles)
        {
            Assert.True((await userManager.AddToRoleAsync(user, role)).Succeeded);
        }

        if (lockoutEnd is not null)
        {
            // Written directly, so a test can create any lockout end, including one in the past.
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var stored = await dbContext.Users.SingleAsync(candidate => candidate.Id == user.Id);
            stored.LockoutEnd = lockoutEnd;
            await dbContext.SaveChangesAsync();
        }
    }

    private static async Task ChangeRolesAsync(
        AuthenticationWebApplicationFactory factory,
        string username,
        string add,
        string? remove = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roleManager.RoleExistsAsync(add))
        {
            Assert.True((await roleManager.CreateAsync(new IdentityRole(add))).Succeeded);
        }

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByNameAsync(username);
        Assert.NotNull(user);
        if (remove is not null)
        {
            Assert.True((await userManager.RemoveFromRoleAsync(user, remove)).Succeeded);
        }

        Assert.True((await userManager.AddToRoleAsync(user, add)).Succeeded);
    }

    private static async Task<ApplicationUser> FindUserAsync(AuthenticationWebApplicationFactory factory, string username)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var user = await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByNameAsync(username);
        Assert.NotNull(user);
        return user;
    }

    private static async Task<HttpClient> SignInAdministratorAsync(AuthenticationWebApplicationFactory factory)
    {
        var client = factory.CreateHttpsClient();
        await SignInAsync(client, AdminUsername);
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
        var response = await client.GetAsync("/api/users" + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        return await ReadJsonAsync(response);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    private static List<string> Usernames(JsonDocument body) =>
        body.RootElement.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("username").GetString()!)
            .ToList();

    private static Dictionary<string, bool> Flags(JsonDocument body, string flag) =>
        body.RootElement.GetProperty("items").EnumerateArray().ToDictionary(
            item => item.GetProperty("username").GetString()!,
            item => item.GetProperty(flag).GetBoolean());

    private static void AssertPaging(JsonDocument body, int page, int itemCount, int totalCount, int totalPages)
    {
        Assert.Equal(page, body.RootElement.GetProperty("page").GetInt32());
        Assert.Equal(25, body.RootElement.GetProperty("pageSize").GetInt32());
        Assert.Equal(itemCount, body.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(totalCount, body.RootElement.GetProperty("totalCount").GetInt32());
        Assert.Equal(totalPages, body.RootElement.GetProperty("totalPages").GetInt32());
        Assert.Equal(totalCount, body.RootElement.GetProperty("activeAccountCount").GetInt32());
    }

    private static void AssertNoStore(HttpResponseMessage response)
    {
        Assert.True(response.Headers.CacheControl?.NoStore, "Cache-Control must contain no-store.");
        Assert.Contains("no-cache", response.Headers.Pragma.Select(value => value.Name));
    }
}
