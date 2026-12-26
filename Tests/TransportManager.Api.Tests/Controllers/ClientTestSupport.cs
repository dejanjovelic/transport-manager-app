using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Controllers;

/// <summary>Setup and assertions shared by the client endpoint tests.</summary>
internal static class ClientTestSupport
{
    private const string Password = "Privremena1!";

    public static async Task<AuthenticationWebApplicationFactory> CreateFactoryAsync(int busyTimeoutSeconds = 5)
    {
        var factory = new AuthenticationWebApplicationFactory(busyTimeoutSeconds: busyTimeoutSeconds);
        await factory.InitializeDatabaseAsync();
        return factory;
    }

    // Written directly to the database, so a test can set any state without going through the API.
    public static async Task<Client> SeedClientAsync(
        AuthenticationWebApplicationFactory factory,
        string name,
        string taxNumber,
        string city = "Beograd",
        bool isActive = true,
        int version = 1)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var client = new Client { Name = name, TaxNumber = taxNumber, City = city, IsActive = isActive, Version = version };
        dbContext.Clients.Add(client);
        await dbContext.SaveChangesAsync();
        return client;
    }

    public static async Task<List<Client>> ClientsAsync(AuthenticationWebApplicationFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Clients.AsNoTracking().ToListAsync();
    }

    public static async Task<HttpClient> SignInNewUserAsync(
        AuthenticationWebApplicationFactory factory,
        string role,
        string username = "korisnik",
        bool mustChangePassword = false)
    {
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            if (!await roleManager.RoleExistsAsync(role))
            {
                Assert.True((await roleManager.CreateAsync(new IdentityRole(role))).Succeeded);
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
            Assert.True((await userManager.AddToRoleAsync(user, role)).Succeeded);
        }

        var client = factory.CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-in")
        {
            Content = JsonContent.Create(new SignInRequestDto { Username = username, Password = Password })
        };
        request.Headers.Add("X-CSRF-TOKEN", await GetTokenAsync(client));
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request)).StatusCode);
        return client;
    }

    public static async Task<string> GetTokenAsync(HttpClient client)
    {
        var token = await client.GetFromJsonAsync<AntiforgeryTokenDto>("/api/auth/antiforgery");
        Assert.NotNull(token);
        return token.RequestToken;
    }

    public static Task<HttpResponseMessage> PostCreateAsync(
        HttpClient client,
        string name,
        string taxNumber,
        string city = "Beograd",
        string? token = null) =>
        PostCreateAsync(client, JsonContent.Create(new { name, taxNumber, city }), token);

    public static async Task<HttpResponseMessage> PostCreateAsync(
        HttpClient client,
        HttpContent content,
        string? token = null,
        bool includeToken = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/clients") { Content = content };
        if (includeToken)
        {
            request.Headers.Add("X-CSRF-TOKEN", token ?? await GetTokenAsync(client));
        }

        return await client.SendAsync(request);
    }

    public static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    public static async Task AssertApiErrorAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        string code,
        string message)
    {
        Assert.Equal(status, response.StatusCode);
        AssertNoStore(response);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(code, body.RootElement.GetProperty("code").GetString());
        Assert.Equal(message, body.RootElement.GetProperty("message").GetString());
    }

    public static async Task AssertEmptyAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        AssertNoStore(response);
    }

    public static async Task<Dictionary<string, string[]>> ReadValidationErrorsAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        return body.RootElement.GetProperty("errors").EnumerateObject()
            .OrderBy(property => property.Name, StringComparer.Ordinal)
            .ToDictionary(
                property => property.Name,
                property => property.Value.EnumerateArray().Select(message => message.GetString()!).ToArray());
    }

    public static void AssertNoStore(HttpResponseMessage response)
    {
        Assert.True(response.Headers.CacheControl?.NoStore, "Cache-Control must contain no-store.");
        Assert.Contains("no-cache", response.Headers.Pragma.Select(value => value.Name));
    }

    /// <summary>Runs one statement on a connection of its own that stays open until disposed.</summary>
    public static async Task<SqliteConnection> ExecuteOnOwnConnectionAsync(string databasePath, string sql)
    {
        var connection = new SqliteConnection($"Data Source={databasePath};Default Timeout=0;Pooling=False");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
        return connection;
    }
}
