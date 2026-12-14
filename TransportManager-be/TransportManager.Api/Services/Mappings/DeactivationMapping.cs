using TransportManager.Api.Services.Dtos;

namespace TransportManager.Api.Services.Mappings;

/// <summary>The stored deactivation of a vehicle or driver, as the API returns it.</summary>
internal static class DeactivationMapping
{
    // An active record has no deactivation. SQLite returns the stored time without a kind; it was
    // written in UTC, so it is marked as UTC and serialized with a trailing Z.
    public static DeactivationDto? ToDto(bool isActive, string? reason, DateTime? deactivatedAtUtc, string? deactivatedByName) =>
        isActive
            ? null
            : new DeactivationDto(
                reason ?? string.Empty,
                DateTime.SpecifyKind(deactivatedAtUtc.GetValueOrDefault(), DateTimeKind.Utc),
                deactivatedByName ?? string.Empty);
}
