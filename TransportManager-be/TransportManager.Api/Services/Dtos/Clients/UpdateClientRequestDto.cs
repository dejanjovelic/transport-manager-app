using System.ComponentModel.DataAnnotations;
using TransportManager.Api.Services.Validation;

namespace TransportManager.Api.Services.Dtos.Clients;

// The fields and rules of CreateClientRequestDto, for the same reasons, plus the version.
public sealed record UpdateClientRequestDto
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

    /// <summary>
    /// The client's version as the caller last read it; compared, never trusted. Nullable so that
    /// a missing version is a field error, not a silent zero.
    /// </summary>
    [Required(ErrorMessage = ClientFieldMessages.Version)]
    public int? Version { get; init; }
}
