namespace TransportManager.Api.Domain;

/// <summary>
/// A city (<c>Grad</c>) in one country. The country, the postal code, and the name together are
/// unique. Cities are never deleted: they are active or inactive.
/// </summary>
public sealed class City
{
    // EF Core finds these fields by name and fills them directly, so loading a city keeps the
    // stored comparison values; every other write goes through the properties below.
    private string _name = string.Empty;
    private string _postalCode = string.Empty;

    public int Id { get; set; }

    public int CountryId { get; set; }

    public required Country Country { get; set; }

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

    /// <summary>The comparison value of <see cref="Name"/>, for example <c>NOVI SAD</c>.</summary>
    public string NameKey { get; private set; } = string.Empty;

    /// <summary>The postal code as the user typed it; setting it also sets <see cref="PostalCodeKey"/>.</summary>
    public required string PostalCode
    {
        get => _postalCode;
        set
        {
            _postalCode = value;
            PostalCodeKey = ComparisonKey.ForPostalCode(value);
        }
    }

    /// <summary>The comparison value of <see cref="PostalCode"/>, for example <c>11000</c>.</summary>
    public string PostalCodeKey { get; private set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    /// <summary>
    /// The optimistic-concurrency token: <c>1</c> for a new city, raised by 1 on every save that
    /// changes the city.
    /// </summary>
    public int Version { get; set; } = 1;
}
