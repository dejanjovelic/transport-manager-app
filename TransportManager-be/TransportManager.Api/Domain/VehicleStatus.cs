using System.Diagnostics.CodeAnalysis;

namespace TransportManager.Api.Domain;

/// <summary>
/// A vehicle operational status (<c>Slobodno</c>, <c>Na servisu</c>, <c>Na turi</c>), separate from
/// the vehicle's <c>Aktivno</c>/<c>Neaktivno</c> state. The table holds only the unique stable code;
/// the Serbian labels come from the frontend's mapping by code.
/// </summary>
public sealed class VehicleStatus
{
    public int Id { get; set; }

    /// <summary>One of <see cref="VehicleStatusCodes"/>.</summary>
    public required string Code { get; set; }
}

/// <summary>The stable codes of the vehicle operational statuses, used in the database and the API.</summary>
public static class VehicleStatusCodes
{
    public const string Available = "AVAILABLE";
    public const string InService = "IN_SERVICE";
    public const string OnTrip = "ON_TRIP";

    /// <summary>Every code the production seed guarantees, in seeding order.</summary>
    public static IReadOnlyList<string> All { get; } = [Available, InService, OnTrip];

    /// <summary>
    /// The code that <paramref name="value"/> names, trimmed and in any letter case, as the role
    /// in a role change (decided by the user on 2026-12-15, vehicles-and-drivers Slice 07).
    /// </summary>
    public static bool TryGetCode(string? value, [NotNullWhen(true)] out string? code)
    {
        var trimmed = value?.Trim();
        code = All.FirstOrDefault(candidate =>
            string.Equals(candidate, trimmed, StringComparison.OrdinalIgnoreCase));
        return code is not null;
    }
}
