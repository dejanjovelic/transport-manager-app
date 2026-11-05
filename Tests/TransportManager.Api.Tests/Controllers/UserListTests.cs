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
        string? phoneNumber = null)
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
