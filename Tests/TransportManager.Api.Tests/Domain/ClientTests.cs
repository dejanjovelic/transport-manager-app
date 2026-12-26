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
}
