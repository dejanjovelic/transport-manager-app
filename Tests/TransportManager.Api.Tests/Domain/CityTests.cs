using TransportManager.Api.Domain;

namespace TransportManager.Api.Tests.Domain;

public sealed class CityTests
{
    private static readonly Country Serbia = new() { Code = "RS", Name = "Srbija" };

    [Fact]
    public void Every_change_of_the_name_or_postal_code_changes_its_comparison_value()
    {
        var city = new City { Name = " novi  sad ", PostalCode = "sw1a-1 aa", Country = Serbia };
        Assert.Equal("NOVI SAD", city.NameKey);
        Assert.Equal("SW1A1AA", city.PostalCodeKey);

        city.Name = "Čačak";
        city.PostalCode = "32 000";

        Assert.Equal("ČAČAK", city.NameKey);
        Assert.Equal("32000", city.PostalCodeKey);
    }

    [Theory]
    [InlineData("S\u030Cabac")]
    [InlineData("s\u030Cabac")]
    public void Name_with_a_separate_accent_has_the_comparison_value_of_the_one_character_form(string name)
    {
        var city = new City { Name = name, PostalCode = "15000", Country = Serbia };

        Assert.Equal("\u0160ABAC", city.NameKey);
    }
}
