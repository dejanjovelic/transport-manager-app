namespace TransportManager.Api.Services.Dtos;

/// <summary>The stored deactivation of an inactive vehicle or driver.</summary>
/// <param name="DeactivatedAt">The moment of the deactivation in UTC, serialized as an ISO 8601 instant ending in <c>Z</c>.</param>
/// <param name="DeactivatedByName">The acting administrator's full name (<c>Ime Prezime</c>) at that moment.</param>
public sealed record DeactivationDto(
    string Reason,
    DateTime DeactivatedAt,
    string DeactivatedByName);
