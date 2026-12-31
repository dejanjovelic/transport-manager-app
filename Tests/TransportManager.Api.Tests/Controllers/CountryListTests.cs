using System.Net;
using TransportManager.Api.Domain;
using static TransportManager.Api.Tests.Controllers.ClientTestSupport;

namespace TransportManager.Api.Tests.Controllers;

public sealed class CountryListTests
{
    [Theory]
    [InlineData(UserRoles.Administrator)]
    [InlineData(UserRoles.Operator)]
    [InlineData(UserRoles.Viewer)]
    public async Task Every_role_with_a_normal_session_gets_all_countries_in_serbian_alphabetical_order(string role)
    {
        await using var factory = await CreateFactoryAsync();
        using var client = await SignInNewUserAsync(factory, role);

        var response = await client.GetAsync("/api/countries");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoStore(response);
        using var body = await ReadJsonAsync(response);
        var countries = body.RootElement.EnumerateArray().ToList();
        Assert.All(
            countries,
            country => Assert.Equal(["id", "name", "code"], country.EnumerateObject().Select(property => property.Name)));
        // Č after C, Lj after L, and Š after S: a letter-by-letter order puts them elsewhere.
        Assert.Equal(
            [
                "AL", "AD", "AT", "BE", "BY", "BA", "BG", "ME", "CZ", "DK", "EE", "FI", "FR", "GR", "NL", "HR", "IE",
                "IS", "IT", "CY", "XK", "LV", "LI", "LT", "LU", "HU", "MT", "MD", "MC", "DE", "NO", "PL", "PT", "RO",
                "RU", "SM", "MK", "SK", "SI", "RS", "ES", "CH", "SE", "TR", "GB", "UA", "VA"
            ],
            countries.Select(country => country.GetProperty("code").GetString()));
        var serbia = countries.Single(country => country.GetProperty("code").GetString() == "RS");
        Assert.Equal("Srbija", serbia.GetProperty("name").GetString());
    }

    [Fact]
    public async Task Anonymous_gets_an_empty_401_and_a_restricted_session_an_empty_403()
    {
        await using var factory = await CreateFactoryAsync();
        using var anonymous = factory.CreateHttpsClient();
        using var restricted = await SignInNewUserAsync(factory, UserRoles.Administrator, mustChangePassword: true);

        await AssertEmptyAsync(await anonymous.GetAsync("/api/countries"), HttpStatusCode.Unauthorized);
        await AssertEmptyAsync(await restricted.GetAsync("/api/countries"), HttpStatusCode.Forbidden);
    }
}
