using TransportManager.Api.Domain;

namespace TransportManager.Api.Tests.Domain;

public sealed class ClientTests
{
    [Fact]
    public void Every_change_of_the_name_or_tax_number_changes_its_comparison_value()
    {
        var client = new Client { Name = " šabac  trans ", TaxNumber = "atu-1.2/3 4", City = "Šabac" };
        Assert.Equal("ŠABAC TRANS", client.NameKey);
        Assert.Equal("ATU1234", client.TaxNumberKey);

        client.Name = "Žitko";
        client.TaxNumber = "99";

        Assert.Equal("ŽITKO", client.NameKey);
        Assert.Equal("99", client.TaxNumberKey);
    }

    [Theory]
    [InlineData("S\u030Cabac Trans")]
    [InlineData("s\u030Cabac  trans")]
    public void Name_with_a_separate_accent_has_the_comparison_value_of_the_one_character_form(string name)
    {
        var client = new Client { Name = name, TaxNumber = "1", City = "Šabac" };

        Assert.Equal("\u0160ABAC TRANS", client.NameKey);
    }
}
