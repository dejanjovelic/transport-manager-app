using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging;
using TransportManager.Api.Domain;
using TransportManager.Api.Tests.Infrastructure;
using static TransportManager.Api.Tests.Controllers.ClientTestSupport;

namespace TransportManager.Api.Tests.Controllers;

/// <summary>Deactivating and reactivating a client, and what each does to editing it.</summary>
public sealed class ClientStatusTests
{
    private const string Deactivate = "deactivate";
    private const string Reactivate = "reactivate";
    private const string AuditFailureMessage = "Injected audit write failure after the client status change.";

    // The stored version is not 1, so a version that is set instead of raised is visible.
    private const int StoredVersion = 4;

    [Theory]
    [InlineData(Deactivate, false)]
    [InlineData(Reactivate, true)]
    public async Task Administrator_changes_only_the_state_and_gets_200_with_the_new_version(string action, bool isActive)
    {
        await using var factory = await CreateFactoryAsync();
        var target = await SeedAsync(factory, isActive: !isActive);
        var other = await SeedClientAsync(factory, "Drugi", "300", isActive: !isActive, version: 7);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        var response = await PostStatusAsync(client, target.Id, action);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        using var body = await ReadJsonAsync(response);
        var reply = body.RootElement;
        Assert.Equal(target.Id, reply.GetProperty("id").GetInt32());
        Assert.Equal("Metalac", reply.GetProperty("name").GetString());
        Assert.Equal("100-123.456", reply.GetProperty("taxNumber").GetString());
        Assert.Equal("Bor", reply.GetProperty("city").GetString());
        Assert.Equal(isActive, reply.GetProperty("isActive").GetBoolean());
        Assert.Equal(StoredVersion + 1, reply.GetProperty("version").GetInt32());

        var clients = await ClientsAsync(factory);
        AssertStored(clients.Single(stored => stored.Id == target.Id), isActive, StoredVersion + 1);
        var untouched = clients.Single(stored => stored.Id == other.Id);
        Assert.Equal(!isActive, untouched.IsActive);
        Assert.Equal(7, untouched.Version);

        using var read = await ReadJsonAsync(await client.GetAsync($"/api/clients/{target.Id}"));
        Assert.Equal(reply.GetRawText(), read.RootElement.GetRawText());
    }

    [Fact]
    public async Task Each_change_adds_one_audit_entry_with_the_user_the_time_and_only_the_state()
    {
        await using var factory = await CreateFactoryAsync();
        var target = await SeedAsync(factory, isActive: true);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator, "admin");

        var before = DateTime.UtcNow;
        Assert.Equal(HttpStatusCode.OK, (await PostStatusAsync(client, target.Id, Deactivate)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostStatusAsync(client, target.Id, Reactivate)).StatusCode);
        var after = DateTime.UtcNow;

        var entries = (await RecoveryTestData.AuditEntriesAsync(factory.Services)).OrderBy(entry => entry.Id).ToList();
        Assert.Equal(["ClientDeactivated", "ClientReactivated"], entries.Select(entry => entry.Operation));
        Assert.Equal(
            ["""{"IsActive":{"Old":true,"New":false}}""", """{"IsActive":{"Old":false,"New":true}}"""],
            entries.Select(entry => entry.Changes));
        Assert.All(entries, entry =>
        {
            Assert.Equal("Client", entry.EntityType);
            Assert.Equal(target.Id.ToString(CultureInfo.InvariantCulture), entry.EntityId);
            Assert.Equal("Metalac", entry.EntityKey);
            Assert.Equal("SignedInUser", entry.ActorType);
            Assert.Equal("admin", entry.ActorName);
            Assert.False(string.IsNullOrEmpty(entry.ActorUserId));
            Assert.InRange(DateTime.SpecifyKind(entry.OccurredAtUtc, DateTimeKind.Utc), before, after);
        });
    }

    [Theory]
    [InlineData(Deactivate)]
    [InlineData(Reactivate)]
    public async Task Operator_viewer_restricted_and_anonymous_callers_are_refused_with_an_empty_reply_and_nothing_changes(string action)
    {
        await using var factory = await CreateFactoryAsync();
        var target = await SeedAsync(factory, isActive: action == Deactivate);
        using var operatorClient = await SignInNewUserAsync(factory, UserRoles.Operator, "operater");
        using var viewer = await SignInNewUserAsync(factory, UserRoles.Viewer, "pregledac");
        using var restricted = await SignInNewUserAsync(
            factory, UserRoles.Administrator, "privremeni", mustChangePassword: true);
        using var anonymous = factory.CreateHttpsClient();

        await AssertEmptyAsync(await PostStatusAsync(operatorClient, target.Id, action), HttpStatusCode.Forbidden);
        await AssertEmptyAsync(await PostStatusAsync(viewer, target.Id, action), HttpStatusCode.Forbidden);
        await AssertEmptyAsync(await PostStatusAsync(restricted, target.Id, action), HttpStatusCode.Forbidden);
        await AssertEmptyAsync(await PostStatusAsync(anonymous, target.Id, action), HttpStatusCode.Unauthorized);

        await AssertNothingChangedAsync(factory, isActive: action == Deactivate);
    }

    [Theory]
    [InlineData(Deactivate)]
    [InlineData(Reactivate)]
    public async Task Missing_or_invalid_anti_forgery_token_is_refused_and_nothing_changes(string action)
    {
        await using var factory = await CreateFactoryAsync();
        var target = await SeedAsync(factory, isActive: action == Deactivate);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        var missing = await PostStatusAsync(client, target.Id, action, includeToken: false);
        var invalid = await PostStatusAsync(client, target.Id, action, token: "invalid");

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await AssertNothingChangedAsync(factory, isActive: action == Deactivate);
    }

    [Theory]
    [InlineData(Deactivate, false, "CLIENT_ALREADY_INACTIVE", "Klijent je već neaktivan.")]
    [InlineData(Reactivate, true, "CLIENT_ALREADY_ACTIVE", "Klijent je već aktivan.")]
    public async Task Wrong_state_returns_the_matching_code_and_an_unknown_identifier_client_not_found_and_nothing_changes(
        string action,
        bool isActive,
        string expectedCode,
        string expectedMessage)
    {
        await using var factory = await CreateFactoryAsync();
        var target = await SeedAsync(factory, isActive);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        await AssertApiErrorAsync(
            await PostStatusAsync(client, target.Id, action), HttpStatusCode.BadRequest, expectedCode, expectedMessage);
        await AssertApiErrorAsync(
            await PostStatusAsync(client, 999, action), HttpStatusCode.NotFound, "CLIENT_NOT_FOUND", "Klijent nije pronađen.");

        await AssertNothingChangedAsync(factory, isActive);
    }

    // Both requests reach the barrier before either transaction begins; the write lock then
    // serializes them, and the second reads what the first one saved.
    [Theory]
    [InlineData(Deactivate, "CLIENT_ALREADY_INACTIVE", "Klijent je već neaktivan.")]
    [InlineData(Reactivate, "CLIENT_ALREADY_ACTIVE", "Klijent je već aktivan.")]
    public async Task Of_two_simultaneous_requests_one_succeeds_and_the_other_gets_the_matching_code(
        string action,
        string expectedCode,
        string expectedMessage)
    {
        await using var factory = await CreateFactoryAsync();
        var target = await SeedAsync(factory, isActive: action == Deactivate);
        using var firstClient = await SignInNewUserAsync(factory, UserRoles.Administrator);
        using var secondClient = await SignInNewUserAsync(factory, UserRoles.Administrator, "drugi");
        var firstToken = await GetTokenAsync(firstClient);
        var secondToken = await GetTokenAsync(secondClient);

        factory.TransactionBarrier.Arm(participantCount: 2);
        var responses = await Task.WhenAll(
            PostStatusAsync(firstClient, target.Id, action, firstToken),
            PostStatusAsync(secondClient, target.Id, action, secondToken));

        Assert.True(factory.TransactionBarrier.Released);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        await AssertApiErrorAsync(
            responses.Single(response => response.StatusCode != HttpStatusCode.OK),
            HttpStatusCode.BadRequest,
            expectedCode,
            expectedMessage);
        AssertStored(Assert.Single(await ClientsAsync(factory)), isActive: action == Reactivate, StoredVersion + 1);
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
        Assert.DoesNotContain(
            factory.LoggerProvider.Records,
            record => record.Level >= LogLevel.Error
                && record.Category.EndsWith("ApiExceptionHandler", StringComparison.Ordinal));
    }

    // The panel was opened at the stored version; the status change raised it.
    [Theory]
    [InlineData(Deactivate)]
    [InlineData(Reactivate)]
    public async Task Panel_opened_before_the_change_gets_409_on_save(string action)
    {
        await using var factory = await CreateFactoryAsync();
        var target = await SeedAsync(factory, isActive: action == Deactivate);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        Assert.Equal(HttpStatusCode.OK, (await PostStatusAsync(client, target.Id, action)).StatusCode);

        await AssertApiErrorAsync(
            await PutUpdateAsync(client, target.Id, StoredVersion),
            HttpStatusCode.Conflict,
            "CLIENT_VERSION_CONFLICT",
            "Klijent je u međuvremenu izmenjen. Učitajte ponovo i ponovite izmenu.");

        AssertStored(Assert.Single(await ClientsAsync(factory)), isActive: action == Reactivate, StoredVersion + 1);
        Assert.Single(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }

    [Fact]
    public async Task Editing_an_inactive_client_returns_client_inactive_and_works_again_after_the_reactivation()
    {
        await using var factory = await CreateFactoryAsync();
        var target = await SeedAsync(factory, isActive: false);
        await SeedClientAsync(factory, "Drugi", "300");
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);

        // A changed save, an unchanged one, and one that repeats another client's values: the
        // inactive state is reported before all of them.
        (string Name, string TaxNumber, string City)[] saves =
            [("Novi", "11", "Niš"), ("Metalac", "100-123.456", "Bor"), ("Drugi", "300", "Bor")];
        foreach (var (name, taxNumber, city) in saves)
        {
            await AssertApiErrorAsync(
                await PutUpdateAsync(client, target.Id, StoredVersion, name, taxNumber, city),
                HttpStatusCode.BadRequest,
                "CLIENT_INACTIVE",
                "Neaktivan klijent se ne može menjati. Da biste ga izmenili, ponovo ga aktivirajte.");
        }

        AssertStored((await ClientsAsync(factory)).Single(stored => stored.Id == target.Id), isActive: false, StoredVersion);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));

        Assert.Equal(HttpStatusCode.OK, (await PostStatusAsync(client, target.Id, Reactivate)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PutUpdateAsync(client, target.Id, StoredVersion + 1)).StatusCode);
        Assert.Equal("Novi", (await ClientsAsync(factory)).Single(stored => stored.Id == target.Id).Name);
    }

    // The trigger fails the audit insert only once the client row already holds the new state and
    // version in the same transaction, so the test proves that the earlier client write is undone.
    [Theory]
    [InlineData(Deactivate)]
    [InlineData(Reactivate)]
    public async Task Failed_audit_write_after_the_change_leaves_the_client_unchanged(string action)
    {
        await using var factory = await CreateFactoryAsync();
        var target = await SeedAsync(factory, isActive: action == Deactivate);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        await using (await ExecuteOnOwnConnectionAsync(
            factory.DatabasePath,
            "CREATE TRIGGER FailAuditAfterClientStatus BEFORE INSERT ON AuditEntries "
            + "WHEN NEW.EntityType = 'Client' AND EXISTS (SELECT 1 FROM Clients "
            + $"WHERE CAST(Id AS TEXT) = NEW.EntityId AND Version = {StoredVersion + 1} "
            + $"AND IsActive = {(action == Reactivate ? 1 : 0)}) "
            + $"BEGIN SELECT RAISE(ABORT, '{AuditFailureMessage}'); END;"))
        {
        }

        var response = await PostStatusAsync(client, target.Id, action);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains(
            factory.LoggerProvider.Records,
            record => record.Exception?.ToString().Contains(AuditFailureMessage, StringComparison.Ordinal) == true);
        await AssertNothingChangedAsync(factory, isActive: action == Deactivate);
    }

    [Theory]
    [InlineData(Deactivate)]
    [InlineData(Reactivate)]
    public async Task Database_that_stays_locked_returns_database_busy_and_a_later_request_succeeds(string action)
    {
        await using var factory = await CreateFactoryAsync(busyTimeoutSeconds: 1);
        var target = await SeedAsync(factory, isActive: action == Deactivate);
        using var client = await SignInNewUserAsync(factory, UserRoles.Administrator);
        var token = await GetTokenAsync(client);

        await using (await ExecuteOnOwnConnectionAsync(factory.DatabasePath, "BEGIN IMMEDIATE;"))
        {
            await AssertApiErrorAsync(
                await PostStatusAsync(client, target.Id, action, token),
                HttpStatusCode.ServiceUnavailable,
                "DATABASE_BUSY",
                "Baza podataka je trenutno zauzeta. Podaci nisu sačuvani. Pokušajte ponovo.");
        }

        await AssertNothingChangedAsync(factory, isActive: action == Deactivate);
        Assert.Equal(HttpStatusCode.OK, (await PostStatusAsync(client, target.Id, action, token)).StatusCode);
    }

    private static Task<Client> SeedAsync(AuthenticationWebApplicationFactory factory, bool isActive) =>
        SeedClientAsync(factory, "Metalac", "100-123.456", "Bor", isActive, StoredVersion);

    private static async Task<HttpResponseMessage> PostStatusAsync(
        HttpClient client,
        int id,
        string action,
        string? token = null,
        bool includeToken = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/clients/{id}/{action}");
        if (includeToken)
        {
            request.Headers.Add("X-CSRF-TOKEN", token ?? await GetTokenAsync(client));
        }

        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> PutUpdateAsync(
        HttpClient client,
        int id,
        int version,
        string name = "Novi",
        string taxNumber = "11",
        string city = "Niš")
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/clients/{id}")
        {
            Content = JsonContent.Create(new { name, taxNumber, city, version })
        };
        request.Headers.Add("X-CSRF-TOKEN", await GetTokenAsync(client));
        return await client.SendAsync(request);
    }

    private static void AssertStored(Client stored, bool isActive, int version)
    {
        Assert.Equal("Metalac", stored.Name);
        Assert.Equal("100-123.456", stored.TaxNumber);
        Assert.Equal("Bor", stored.City);
        Assert.Equal(isActive, stored.IsActive);
        Assert.Equal(version, stored.Version);
    }

    /// <summary>The only client still has every stored value, state, and version, and nothing was audited.</summary>
    private static async Task AssertNothingChangedAsync(AuthenticationWebApplicationFactory factory, bool isActive)
    {
        AssertStored(Assert.Single(await ClientsAsync(factory)), isActive, StoredVersion);
        Assert.Empty(await RecoveryTestData.AuditEntriesAsync(factory.Services));
    }
}
