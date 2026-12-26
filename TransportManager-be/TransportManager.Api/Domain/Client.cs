namespace TransportManager.Api.Domain;

/// <summary>
/// A client (<c>Klijent</c>): the company that is invoiced for a trip. Clients are never deleted:
/// they are active or inactive.
/// </summary>
public sealed class Client
{
    // EF Core finds these fields by name and fills them directly, so loading a client keeps the
    // stored comparison values; every other write goes through the properties below.
    private string _name = string.Empty;
    private string _taxNumber = string.Empty;

    public int Id { get; set; }

    /// <summary>The name as shown; setting it also sets <see cref="NameKey"/>.</summary>
    public required string Name
    {
        get => _name;
        set
        {
            _name = value;
            NameKey = ComparisonKey.ForName(value);
        }
    }

    /// <summary>The unique comparison value of <see cref="Name"/>, for example <c>ŠABAC TRANS</c>.</summary>
    public string NameKey { get; private set; } = string.Empty;

    /// <summary>The tax number (<c>PIB</c>) as the user typed it; setting it also sets <see cref="TaxNumberKey"/>.</summary>
    public required string TaxNumber
    {
        get => _taxNumber;
        set
        {
            _taxNumber = value;
            TaxNumberKey = ComparisonKey.ForTaxNumber(value);
        }
    }

    /// <summary>The unique comparison value of <see cref="TaxNumber"/>, for example <c>100123456</c>.</summary>
    public string TaxNumberKey { get; private set; } = string.Empty;

    /// <summary>Free text that helps users recognize the client; not connected to the city list.</summary>
    public required string City { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>
    /// The optimistic-concurrency token: <c>1</c> for a new client, raised by 1 on every save that
    /// changes the client.
    /// </summary>
    public int Version { get; set; } = 1;
}
