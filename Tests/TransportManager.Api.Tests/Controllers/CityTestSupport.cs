using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Infrastructure;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Controllers;

/// <summary>
/// Setup of the city endpoint tests. The countries come from the production seed, which runs when
/// the test host starts; the general helpers are in <see cref="ClientTestSupport"/>.
/// </summary>
internal static class CityTestSupport
{
    public static async Task<int> CountryIdAsync(AuthenticationWebApplicationFactory factory, string code)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<AppDbContext>().Countries
            .SingleAsync(country => country.Code == code)).Id;
    }

    // Written directly to the database, so a test can set any state without going through the API.
    public static async Task<City> SeedCityAsync(
        AuthenticationWebApplicationFactory factory,
        string name,
        string postalCode,
        string countryCode = "RS",
        bool isActive = true,
        int version = 1)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var city = new City
        {
            Name = name,
            PostalCode = postalCode,
            Country = await dbContext.Countries.SingleAsync(country => country.Code == countryCode),
            IsActive = isActive,
            Version = version
        };
        dbContext.Cities.Add(city);
        await dbContext.SaveChangesAsync();
        return city;
    }

    public static async Task<List<City>> CitiesAsync(AuthenticationWebApplicationFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Cities
            .AsNoTracking().Include(city => city.Country).ToListAsync();
    }

    public static Task<HttpResponseMessage> PostCityAsync(
        HttpClient client,
        string name,
        string postalCode,
        int? countryId,
        string? token = null) =>
        PostCityAsync(client, JsonContent.Create(new { name, postalCode, countryId }), token);

    public static async Task<HttpResponseMessage> PostCityAsync(
        HttpClient client,
        HttpContent content,
        string? token = null,
        bool includeToken = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/cities") { Content = content };
        if (includeToken)
        {
            request.Headers.Add("X-CSRF-TOKEN", token ?? await ClientTestSupport.GetTokenAsync(client));
        }

        return await client.SendAsync(request);
    }
}
