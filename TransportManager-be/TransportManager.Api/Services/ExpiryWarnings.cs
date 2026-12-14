using TransportManager.Api.Services.Dtos.Vehicles;

namespace TransportManager.Api.Services;

/// <summary>
/// The <c>Uskoro ističe</c> and <c>Isteklo</c> rule for a vehicle's registration expiration and
/// next inspection dates (docs/DESIGN.md, "Vehicles, drivers, and mileage").
/// </summary>
public static class ExpiryWarnings
{
    /// <summary>The warning begins this many calendar days before the date.</summary>
    public const int ExpiringSoonDays = 30;

    /// <summary>
    /// <c>expired</c> from the day after <paramref name="date"/>; <c>expiringSoon</c> from 30
    /// calendar days before it through the date itself; otherwise, or without a date, <c>none</c>.
    /// </summary>
    /// <param name="today">The server's local calendar date, never the browser's.</param>
    public static ExpiryWarning For(DateOnly? date, DateOnly today)
    {
        if (date is not { } value)
        {
            return ExpiryWarning.None;
        }

        if (today > value)
        {
            return ExpiryWarning.Expired;
        }

        return today >= value.AddDays(-ExpiringSoonDays) ? ExpiryWarning.ExpiringSoon : ExpiryWarning.None;
    }
}
