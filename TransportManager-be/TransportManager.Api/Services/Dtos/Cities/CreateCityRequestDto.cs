using System.ComponentModel.DataAnnotations;
using TransportManager.Api.Services.Validation;

namespace TransportManager.Api.Services.Dtos.Cities;

// Properties, not a positional record, for the same reasons as CreateDriverRequestDto. The format
// attributes ignore blank values, so a blank field reports only its message once.
public sealed record CreateCityRequestDto
{
    [Required(ErrorMessage = CityFieldMessages.Name)]
    [NormalizedMaxLength(CityFieldLimits.NameMaxLength, ErrorMessage = CityFieldMessages.Name)]
    public string Name { get; init; } = string.Empty;

    /// <summary>Trimmed only, so the code is stored and shown as the user typed it.</summary>
    [Required(ErrorMessage = CityFieldMessages.PostalCode)]
    [PostalCode(ErrorMessage = CityFieldMessages.PostalCode)]
    public string PostalCode { get; init; } = string.Empty;

    /// <summary>Nullable so that a missing country is a field error, not a silent zero.</summary>
    [Required(ErrorMessage = CityFieldMessages.Country)]
    public int? CountryId { get; init; }
}
