using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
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

public sealed class DriverCreateTests
{
    private const string Password = "Privremena1!";
    private const string Username = "korisnik";

    private const string FirstNameMessage = "Ime je obavezno i može imati najviše 100 karaktera.";
    private const string LastNameMessage = "Prezime je obavezno i može imati najviše 100 karaktera.";
    private const string PhoneMessage = "Broj telefona može imati najviše 32 karaktera.";
    private const string NoteMessage = "Napomena može imati najviše 1000 karaktera.";

    private const string AuditFailureMessage = "Injected audit write failure after the driver insert.";

    [Theory]
    [InlineData(UserRoles.Operator)]
    [InlineData(UserRoles.Administrator)]
    public async Task Operator_and_administrator_get_201_with_the_new_driver_and_a_location_that_resolves(string role)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, role);

        var response = await PostCreateAsync(client, ValidRequest());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        AssertNoStore(response);
        using var body = await ReadJsonAsync(response);
        var created = body.RootElement;
        Assert.Equal(
            ["id", "firstName", "lastName", "phoneNumber", "note", "currentVehicle", "isActive", "deactivation", "version"],
            created.EnumerateObject().Select(property => property.Name));
        Assert.Equal("Marko", created.GetProperty("firstName").GetString());
        Assert.Equal("Petrović", created.GetProperty("lastName").GetString());
        Assert.Equal("064 123 4567", created.GetProperty("phoneNumber").GetString());
        Assert.Equal("Vozi kamion.", created.GetProperty("note").GetString());
        Assert.True(created.GetProperty("isActive").GetBoolean());
        Assert.Equal(JsonValueKind.Null, created.GetProperty("deactivation").ValueKind);
        Assert.Equal(1, created.GetProperty("version").GetInt32());

        var id = created.GetProperty("id").GetInt32();
        var location = response.Headers.Location;
        Assert.NotNull(location);
        Assert.EndsWith($"/api/drivers/{id}", location.ToString(), StringComparison.Ordinal);

        var read = await client.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(created.GetRawText(), (await ReadJsonAsync(read)).RootElement.GetRawText());

        var stored = Assert.Single(await DriversAsync(factory));
        Assert.Equal(id, stored.Id);
        Assert.True(stored.IsActive);
        Assert.Equal(1, stored.Version);
        Assert.Null(stored.DeactivationReason);
    }

    [Fact]
    public async Task Viewer_reads_a_driver_by_identifier()
    {
        await using var factory = await CreateFactoryAsync();
        var driver = await SeedDriverAsync(factory, "Marko", "Petrović");
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        var response = await client.GetAsync($"/api/drivers/{driver.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(driver.Id, body.RootElement.GetProperty("id").GetInt32());
        Assert.Equal("Petrović", body.RootElement.GetProperty("lastName").GetString());
    }

    [Fact]
    public async Task Unknown_identifier_returns_driver_not_found()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedDriverAsync(factory, "Marko", "Petrović");
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        var response = await client.GetAsync("/api/drivers/999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertNoStore(response);
        await AssertApiErrorAsync(response, "DRIVER_NOT_FOUND", "Vozač nije pronađen.");
    }

    [Fact]
    public async Task Identifier_that_is_not_a_whole_number_is_an_unknown_api_path()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        var response = await client.GetAsync("/api/drivers/abc");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        AssertNoStore(response);
    }

    [Fact]
    public async Task Viewer_gets_an_empty_403_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Viewer);

        var response = await PostCreateAsync(client, ValidRequest());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        AssertNoStore(response);
        await AssertNothingWrittenAsync(factory);
    }

    [Fact]
    public async Task Restricted_session_gets_an_empty_403_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        await SeedUserAsync(factory, "privremeni", [UserRoles.Administrator], mustChangePassword: true);
        using var client = factory.CreateHttpsClient();
        await SignInAsync(client, "privremeni");

        var response = await PostCreateAsync(client, ValidRequest());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        await AssertNothingWrittenAsync(factory);
    }

    [Fact]
    public async Task Anonymous_request_gets_an_empty_401_and_nothing_is_written()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = factory.CreateHttpsClient();

        var response = await PostCreateAsync(client, ValidRequest());
        var read = await client.GetAsync("/api/drivers/1");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, read.StatusCode);
        await AssertNothingWrittenAsync(factory);
    }

    [Fact]
    public async Task Missing_or_invalid_antiforgery_token_returns_400_and_writes_nothing()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var missing = await PostCreateAsync(client, ValidRequest(), includeToken: false);
        var invalid = await PostCreateAsync(client, ValidRequest(), token: "neispravan-token");

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await AssertNothingWrittenAsync(factory);
    }

    // The HTTP cases get their role claims from the database in an order the test cannot choose;
    // this evaluates the registered policy with both claim orders deterministically.
    [Theory]
    [InlineData(UserRoles.Viewer, UserRoles.Operator)]
    [InlineData(UserRoles.Operator, UserRoles.Viewer)]
    [InlineData(UserRoles.Operator, UserRoles.Administrator)]
    [InlineData(UserRoles.Administrator, UserRoles.Operator)]
    public async Task Operator_or_administrator_policy_rejects_a_second_role_claim_in_either_order(
        string firstRole,
        string secondRole)
    {
        await using var factory = new AuthenticationWebApplicationFactory();
        var authorization = factory.Services.GetRequiredService<IAuthorizationService>();

        var several = await authorization.AuthorizeAsync(
            CreatePrincipal(firstRole, secondRole), AuthenticationPolicies.OperatorOrAdministrator);

        Assert.False(several.Succeeded);
    }

    [Theory]
    [InlineData(UserRoles.Operator, true)]
    [InlineData(UserRoles.Administrator, true)]
    [InlineData(UserRoles.Viewer, false)]
    public async Task Operator_or_administrator_policy_accepts_exactly_one_allowed_role(string role, bool accepted)
    {
        await using var factory = new AuthenticationWebApplicationFactory();
        var authorization = factory.Services.GetRequiredService<IAuthorizationService>();

        var result = await authorization.AuthorizeAsync(
            CreatePrincipal(role), AuthenticationPolicies.OperatorOrAdministrator);

        Assert.Equal(accepted, result.Succeeded);
    }

    [Fact]
    public async Task Every_invalid_field_is_reported_at_once_under_its_camel_case_key_with_its_serbian_message()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PostCreateAsync(client, new Dictionary<string, object?>
        {
            ["firstName"] = "   ",
            ["lastName"] = new string('P', 101),
            ["phoneNumber"] = new string('1', 33),
            ["note"] = new string('n', 1001)
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoStore(response);
        var errors = await ReadValidationErrorsAsync(response);
        Assert.Equal(["firstName", "lastName", "note", "phoneNumber"], errors.Keys);
        Assert.Equal([FirstNameMessage], errors["firstName"]);
        Assert.Equal([LastNameMessage], errors["lastName"]);
        Assert.Equal([PhoneMessage], errors["phoneNumber"]);
        Assert.Equal([NoteMessage], errors["note"]);
        await AssertNothingWrittenAsync(factory);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"firstName":null,"lastName":""}""")]
    public async Task Missing_names_report_only_their_required_message(string json)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PostCreateAsync(client, new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = await ReadValidationErrorsAsync(response);
        Assert.Equal(["firstName", "lastName"], errors.Keys);
        Assert.Equal([FirstNameMessage], errors["firstName"]);
        Assert.Equal([LastNameMessage], errors["lastName"]);
        await AssertNothingWrittenAsync(factory);
    }

    public static TheoryData<string, string, bool> FieldBoundaries() => new()
    {
        { "firstName", new string('I', 100), true },
        { "firstName", new string('I', 101), false },
        { "lastName", new string('P', 100), true },
        { "lastName", new string('P', 101), false },
        // Leading and trailing whitespace does not count.
        { "lastName", "  " + new string('P', 100) + "  ", true },
        { "phoneNumber", new string('1', 32), true },
        { "phoneNumber", new string('1', 33), false },
        // 33 characters with one inner double space: 32 after whitespace normalization.
        { "phoneNumber", new string('1', 16) + "  " + new string('1', 15), true },
        { "note", new string('n', 1000), true },
        { "note", new string('n', 1001), false },
        { "note", "\n " + new string('n', 1000) + " \n", true }
    };

    [Theory]
    [MemberData(nameof(FieldBoundaries))]
    public async Task Length_limits_hold_at_their_exact_boundaries(string field, string value, bool accepted)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var request = ValidRequest();
        request[field] = value;

        var response = await PostCreateAsync(client, request);

        if (accepted)
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            Assert.Single(await DriversAsync(factory));
        }
        else
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal([field], (await ReadValidationErrorsAsync(response)).Keys);
            await AssertNothingWrittenAsync(factory);
        }
    }

    // A check of the trimmed value alone would count 101 characters and reject these names.
    [Theory]
    [InlineData("firstName")]
    [InlineData("lastName")]
    public async Task Name_of_101_characters_with_one_inner_double_space_is_checked_after_normalization(string field)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var request = ValidRequest();
        request[field] = new string('A', 50) + "  " + new string('B', 49);

        var response = await PostCreateAsync(client, request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var stored = Assert.Single(await DriversAsync(factory));
        var expected = new string('A', 50) + " " + new string('B', 49);
        Assert.Equal(expected, field == "firstName" ? stored.FirstName : stored.LastName);
        Assert.Equal(100, expected.Length);
    }

    [Fact]
    public async Task Names_and_phone_are_whitespace_normalized_and_the_note_is_trimmed_with_its_line_breaks()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PostCreateAsync(client, new Dictionary<string, object?>
        {
            ["firstName"] = "  Marko   Ivan ",
            ["lastName"] = "\tPetrović  Jović  ",
            ["phoneNumber"] = "  064   123  4567 ",
            ["note"] = "\n  Prvi red\nDrugi  red\r\n\nTreći red  \n"
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var stored = Assert.Single(await DriversAsync(factory));
        Assert.Equal("Marko Ivan", stored.FirstName);
        Assert.Equal("Petrović Jović", stored.LastName);
        Assert.Equal("064 123 4567", stored.PhoneNumber);
        Assert.Equal("Prvi red\nDrugi  red\r\n\nTreći red", stored.Note);
        using var body = await ReadJsonAsync(response);
        Assert.Equal("Prvi red\nDrugi  red\r\n\nTreći red", body.RootElement.GetProperty("note").GetString());
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("   ", " \r\n\t ")]
    public async Task Blank_phone_and_note_are_stored_as_null(string? phoneNumber, string? note)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        var response = await PostCreateAsync(client, new Dictionary<string, object?>
        {
            ["firstName"] = "Marko",
            ["lastName"] = "Petrović",
            ["phoneNumber"] = phoneNumber,
            ["note"] = note
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var stored = Assert.Single(await DriversAsync(factory));
        Assert.Null(stored.PhoneNumber);
        Assert.Null(stored.Note);
    }

    [Fact]
    public async Task Successful_create_adds_exactly_one_driver_created_audit_entry_for_the_acting_user()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var actor = await FindUserAsync(factory, Username);

        var response = await PostCreateAsync(client, ValidRequest());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var driver = Assert.Single(await DriversAsync(factory));
        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.Equal(AuditActorTypes.SignedInUser, entry.ActorType);
        Assert.Equal(actor.Id, entry.ActorUserId);
        Assert.Equal(Username, entry.ActorName);
        Assert.Equal("DriverCreated", entry.Operation);
        Assert.Equal("Driver", entry.EntityType);
        Assert.Equal(driver.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), entry.EntityId);
        Assert.Equal("Petrović Marko", entry.EntityKey);
        Assert.Equal(DateTime.UtcNow, entry.OccurredAtUtc, TimeSpan.FromMinutes(1));

        using var changes = JsonDocument.Parse(entry.Changes);
        var root = changes.RootElement;
        Assert.Equal(
            ["FirstName", "LastName", "PhoneNumber", "Note", "IsActive"],
            root.EnumerateObject().Select(property => property.Name));
        AssertCreated(root, "FirstName", "Marko");
        AssertCreated(root, "LastName", "Petrović");
        AssertCreated(root, "PhoneNumber", "064 123 4567");
        AssertCreated(root, "Note", "Vozi kamion.");
        Assert.Equal(JsonValueKind.Null, root.GetProperty("IsActive").GetProperty("Old").ValueKind);
        Assert.True(root.GetProperty("IsActive").GetProperty("New").GetBoolean());
    }

    [Fact]
    public async Task Blank_phone_and_note_are_recorded_as_null_in_the_audit_entry()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        var request = ValidRequest();
        request["phoneNumber"] = " ";
        request["note"] = null;

        Assert.Equal(HttpStatusCode.Created, (await PostCreateAsync(client, request)).StatusCode);

        var entry = Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        using var changes = JsonDocument.Parse(entry.Changes);
        Assert.Equal(JsonValueKind.Null, changes.RootElement.GetProperty("PhoneNumber").GetProperty("New").ValueKind);
        Assert.Equal(JsonValueKind.Null, changes.RootElement.GetProperty("Note").GetProperty("New").ValueKind);
    }

    // The trigger fails the audit insert only once the driver row already exists in the same
    // transaction, so the test proves that an earlier, successful write is undone.
    [Fact]
    public async Task Failed_audit_write_after_the_driver_insert_saves_no_driver()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        await InstallAuditFailureAfterDriverInsertAsync(factory.DatabasePath);

        var response = await PostCreateAsync(client, ValidRequest());

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        await AssertApiErrorAsync(response, "UNEXPECTED_ERROR", "Došlo je do neočekivane greške na serveru.");
        Assert.True(AuditFailureWasLogged(factory.LoggerProvider), "The injected audit failure did not fire.");
        await AssertNothingWrittenAsync(factory);
    }

    [Fact]
    public async Task Exhausted_busy_retries_return_503_database_busy_and_commit_nothing()
    {
        await using var factory = await CreateFactoryAsync(busyTimeoutSeconds: 1);
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);
        var token = await GetTokenAsync(client);

        HttpResponseMessage response;
        await using (var writeLock = await AcquireWriteLockAsync(factory.DatabasePath))
        {
            response = await PostCreateAsync(client, ValidRequest(), token);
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
            entry => entry.Contains("DriverCreateTransaction exhausted its retry budget after 3 attempts", StringComparison.Ordinal));
        await AssertNothingWrittenAsync(factory);
    }

    [Fact]
    public async Task Names_are_not_unique()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, UserRoles.Operator);

        Assert.Equal(HttpStatusCode.Created, (await PostCreateAsync(client, ValidRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await PostCreateAsync(client, ValidRequest())).StatusCode);

        Assert.Equal(2, (await DriversAsync(factory)).Select(driver => driver.Id).Distinct().Count());
        Assert.Equal(2, (await RecoveryTestData.AuditEntriesAsync(factory.Services)).Count);
    }

    private static Dictionary<string, object?> ValidRequest() => new()
    {
        ["firstName"] = "Marko",
        ["lastName"] = "Petrović",
        ["phoneNumber"] = "064 123 4567",
        ["note"] = "Vozi kamion."
    };

    private static void AssertCreated(JsonElement root, string field, string expected)
    {
        var change = root.GetProperty(field);
        Assert.Equal(JsonValueKind.Null, change.GetProperty("Old").ValueKind);
        Assert.Equal(expected, change.GetProperty("New").GetString());
    }

    private static async Task InstallAuditFailureAfterDriverInsertAsync(string databasePath)
    {
        await using var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        await connection.OpenAsync();
        await ExecuteAsync(
            connection,
            "CREATE TRIGGER FailAuditAfterDriverInsert BEFORE INSERT ON AuditEntries "
            + "WHEN NEW.EntityType = 'Driver' AND EXISTS (SELECT 1 FROM Drivers WHERE CAST(Id AS TEXT) = NEW.EntityId) "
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

    private static async Task AssertNothingWrittenAsync(AuthenticationWebApplicationFactory factory)
    {
        Assert.Empty(await DriversAsync(factory));
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    private static async Task<List<Driver>> DriversAsync(AuthenticationWebApplicationFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Drivers.AsNoTracking().ToListAsync();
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

    private static async Task<Dictionary<string, string[]>> ReadValidationErrorsAsync(HttpResponseMessage response)
    {
        using var body = await ReadJsonAsync(response);
        return body.RootElement.GetProperty("errors").EnumerateObject()
            .OrderBy(property => property.Name, StringComparer.Ordinal)
            .ToDictionary(
                property => property.Name,
                property => property.Value.EnumerateArray().Select(message => message.GetString()!).ToArray());
    }

    private static Task<HttpResponseMessage> PostCreateAsync(
        HttpClient client,
        Dictionary<string, object?> body,
        string? token = null,
        bool includeToken = true) =>
        PostCreateAsync(client, JsonContent.Create(body), token, includeToken);

    private static async Task<HttpResponseMessage> PostCreateAsync(
        HttpClient client,
        HttpContent content,
        string? token = null,
        bool includeToken = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/drivers") { Content = content };
        if (includeToken)
        {
            request.Headers.Add("X-CSRF-TOKEN", token ?? await GetTokenAsync(client));
        }

        return await client.SendAsync(request);
    }

    private static async Task<string> GetTokenAsync(HttpClient client)
    {
        var token = await client.GetFromJsonAsync<AntiforgeryTokenDto>("/api/auth/antiforgery");
        Assert.NotNull(token);
        return token.RequestToken;
    }

    private static ClaimsPrincipal CreatePrincipal(params string[] roles)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, Username),
            new(AuthenticationClaimTypes.RequiresPasswordChange, bool.FalseString)
        };
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "Test"));
    }

    private static async Task<AuthenticationWebApplicationFactory> CreateFactoryAsync(int busyTimeoutSeconds = 5)
    {
        var factory = new AuthenticationWebApplicationFactory(busyTimeoutSeconds: busyTimeoutSeconds);
        await factory.InitializeDatabaseAsync();
        return factory;
    }

    // Written directly: this slice adds no other way to create a driver with a chosen name.
    private static async Task<Driver> SeedDriverAsync(AuthenticationWebApplicationFactory factory, string firstName, string lastName)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var driver = new Driver { FirstName = firstName, LastName = lastName };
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

    private static async Task<SqliteConnection> AcquireWriteLockAsync(string databasePath)
    {
        var connection = new SqliteConnection($"Data Source={databasePath};Default Timeout=0;Pooling=False");
        await connection.OpenAsync();
        await ExecuteAsync(connection, "BEGIN IMMEDIATE;");
        return connection;
    }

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
