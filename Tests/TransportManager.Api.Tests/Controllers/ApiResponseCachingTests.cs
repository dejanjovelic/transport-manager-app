using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Controllers;

public sealed class ApiResponseCachingTests
{
    private const string Password = "Privremena1!";
    private const string IndexHtml = "<!doctype html><title>spa-index-marker</title>";
    private const string AppScript = "console.log('static-asset-marker');";

    public static TheoryData<string, bool> UnknownApiRequests => new()
    {
        { "GET", false },
        { "POST", false },
        { "PUT", false },
        { "DELETE", false },
        { "GET", true },
        { "POST", true },
        { "PUT", true },
        { "DELETE", true }
    };

    [Fact]
    public async Task Successful_api_response_is_not_stored()
    {
        await using var factory = await CreateFactoryAsync();
        await CreateUserAsync(factory);
        using var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client)).StatusCode);

        var response = await client.GetAsync("/api/auth/session");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertApiNoStore(response);
    }

    [Fact]
    public async Task Endpoint_cache_headers_are_replaced_by_no_store()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = factory.CreateHttpsClient();

        // Antiforgery token generation sets its own "no-cache, no-store".
        var response = await client.GetAsync("/api/auth/antiforgery");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertApiNoStore(response);
    }

    [Fact]
    public async Task Automatic_validation_response_is_not_stored()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = factory.CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-in")
        {
            Content = JsonContent.Create(new { })
        };
        request.Headers.Add("X-CSRF-TOKEN", await GetTokenAsync(client));

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        AssertApiNoStore(response);
    }

    [Fact]
    public async Task Anonymous_request_to_protected_endpoint_is_rejected_and_not_stored()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = factory.CreateHttpsClient();

        var response = await client.GetAsync("/api/application/access");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        AssertApiNoStore(response);
    }

    [Theory]
    [MemberData(nameof(UnknownApiRequests))]
    public async Task Unknown_api_path_returns_empty_not_found_for_every_method_and_caller(
        string method,
        bool signedIn)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = factory.CreateHttpsClient();
        if (signedIn)
        {
            await CreateUserAsync(factory);
            Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client)).StatusCode);
        }

        using var request = new HttpRequestMessage(new HttpMethod(method), "/api/does-not-exist");
        var response = await client.SendAsync(request);

        await AssertEmptyApiNotFoundAsync(response);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Unsupported_method_on_existing_api_path_returns_empty_not_found(bool signedIn)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = factory.CreateHttpsClient();
        if (signedIn)
        {
            await CreateUserAsync(factory);
            Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client)).StatusCode);
        }

        var response = await client.PutAsync("/api/auth/session", content: null);

        await AssertEmptyApiNotFoundAsync(response);
    }

    // "/index.html" comes from the static file middleware; "/" and the client routes, including
    // an extensionless path under /assets, come from the fallback.
    [Theory]
    [InlineData("/")]
    [InlineData("/index.html")]
    [InlineData("/vozila")]
    [InlineData("/korisnici")]
    [InlineData("/assets/nepostojece")]
    public async Task Index_is_served_with_no_cache_and_without_api_headers(string path)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = factory.CreateHttpsClient();

        var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(IndexHtml, await response.Content.ReadAsStringAsync());
        AssertIndexNoCache(response);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/vozila")]
    public async Task Unchanged_index_revalidates_with_not_modified_and_no_cache(string path)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = factory.CreateHttpsClient();
        var first = await client.GetAsync(path);
        var etag = first.Headers.ETag;
        Assert.NotNull(etag);
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.IfNoneMatch.Add(etag);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotModified, response.StatusCode);
        AssertIndexNoCache(response);
    }

    [Fact]
    public async Task Hashed_asset_may_be_cached_long_term_without_api_headers()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = factory.CreateHttpsClient();

        var response = await client.GetAsync("/assets/app.js");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(AppScript, await response.Content.ReadAsStringAsync());
        Assert.Equal(
            "public, max-age=31536000, immutable",
            response.Headers.CacheControl?.ToString());
        AssertNoApiHeaders(response);
    }

    [Fact]
    public void No_controller_or_action_declares_its_own_response_caching()
    {
        var controllers = typeof(Program).Assembly
            .GetTypes()
            .Where(type => typeof(ControllerBase).IsAssignableFrom(type) && !type.IsAbstract);

        var declarations = controllers
            .Where(type => type.IsDefined(typeof(ResponseCacheAttribute), inherit: true))
            .Select(type => type.FullName!)
            .Concat(controllers
                .SelectMany(type => type.GetMethods(BindingFlags.Instance | BindingFlags.Public))
                .Where(method => method.IsDefined(typeof(ResponseCacheAttribute), inherit: true))
                .Select(method => $"{method.DeclaringType!.FullName}.{method.Name}"))
            .ToArray();

        Assert.Empty(declarations);
    }

    private static async Task AssertEmptyApiNotFoundAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        AssertApiNoStore(response);
    }

    private static void AssertApiNoStore(HttpResponseMessage response)
    {
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("no-cache", Assert.Single(response.Headers.Pragma).Name);
    }

    private static void AssertIndexNoCache(HttpResponseMessage response)
    {
        Assert.Equal("no-cache", response.Headers.CacheControl?.ToString());
        AssertNoApiHeaders(response);
    }

    private static void AssertNoApiHeaders(HttpResponseMessage response)
    {
        Assert.False(response.Headers.CacheControl?.NoStore ?? false);
        Assert.Empty(response.Headers.Pragma);
    }

    private static async Task<AuthenticationWebApplicationFactory> CreateFactoryAsync()
    {
        var factory = new AuthenticationWebApplicationFactory(
            webRootFiles: new Dictionary<string, string>
            {
                ["index.html"] = IndexHtml,
                [Path.Combine("assets", "app.js")] = AppScript
            });
        await factory.InitializeDatabaseAsync();
        return factory;
    }

    private static async Task CreateUserAsync(AuthenticationWebApplicationFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roleManager.RoleExistsAsync(UserRoles.Administrator))
        {
            Assert.True((await roleManager.CreateAsync(new IdentityRole(UserRoles.Administrator))).Succeeded);
        }

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = "administrator",
            FirstName = "Petar",
            LastName = "Petrović",
            IsActive = true,
            MustChangePassword = false
        };
        Assert.True((await userManager.CreateAsync(user, Password)).Succeeded);
        Assert.True((await userManager.AddToRoleAsync(user, UserRoles.Administrator)).Succeeded);
    }

    private static async Task<HttpResponseMessage> SignInAsync(HttpClient client)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/sign-in")
        {
            Content = JsonContent.Create(new SignInRequestDto { Username = "administrator", Password = Password })
        };
        request.Headers.Add("X-CSRF-TOKEN", await GetTokenAsync(client));
        return await client.SendAsync(request);
    }

    private static async Task<string> GetTokenAsync(HttpClient client)
    {
        var token = await client.GetFromJsonAsync<AntiforgeryTokenDto>("/api/auth/antiforgery");
        Assert.NotNull(token);
        return token.RequestToken;
    }
}
