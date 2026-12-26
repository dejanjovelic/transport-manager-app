using System.ComponentModel.DataAnnotations;
using TransportManager.Api.Services.Validation;

namespace TransportManager.Api.Services.Dtos.Clients;

// Properties, not a positional record, for the same reasons as CreateDriverRequestDto. The format
// attributes ignore blank values, so a blank field reports only its message once.
public sealed record CreateClientRequestDto
{
    [Required(ErrorMessage = ClientFieldMessages.Name)]
    [NormalizedMaxLength(ClientFieldLimits.NameMaxLength, ErrorMessage = ClientFieldMessages.Name)]
    public string Name { get; init; } = string.Empty;

    /// <summary>Trimmed only, so the number is stored and shown as the user typed it.</summary>
    [Required(ErrorMessage = ClientFieldMessages.TaxNumber)]
    [TaxNumber(ErrorMessage = ClientFieldMessages.TaxNumber)]
    public string TaxNumber { get; init; } = string.Empty;

    [Required(ErrorMessage = ClientFieldMessages.City)]
    [NormalizedMaxLength(ClientFieldLimits.CityMaxLength, ErrorMessage = ClientFieldMessages.City)]
    public string City { get; init; } = string.Empty;
}
