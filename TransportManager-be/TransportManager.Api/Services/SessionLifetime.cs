using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Services.Models;

namespace TransportManager.Api.Services;

/// <summary>
/// Session lifetime rules applied to the authentication ticket. The idle deadline is the
/// ticket's <see cref="AuthenticationProperties.ExpiresUtc"/>; the absolute deadline is fixed
/// at sign-in, stored inside the protected ticket and never moved.
/// </summary>
public static class SessionLifetime
{
    public const string AbsoluteExpiresItem = ".transport_manager.absolute_expires_utc";

    public static AuthenticationProperties CreateSignInProperties(
        SessionLifetimeOptions options,
        DateTimeOffset now)
    {
        var properties = new AuthenticationProperties
        {
            AllowRefresh = false,
            IsPersistent = false,
            IssuedUtc = now,
            ExpiresUtc = now + options.IdleTimeout
        };
        properties.Items[AbsoluteExpiresItem] = (now + options.AbsoluteLifetime)
            .ToString("O", CultureInfo.InvariantCulture);
        return properties;
    }

    /// <summary>
    /// A ticket without an absolute deadline was not issued under these rules and is invalid.
    /// </summary>
    public static bool IsWithinAbsoluteLifetime(AuthenticationProperties properties, DateTimeOffset now) =>
        ReadAbsoluteExpiry(properties) is { } absoluteExpiry && now < absoluteExpiry;

    /// <summary>
    /// Moves the idle deadline to a full idle period from now, capped at the absolute deadline.
    /// Returns <see langword="false"/> and leaves the ticket unchanged when the ticket is
    /// already outside its absolute or idle lifetime.
    /// </summary>
    public static bool TryRenewIdlePeriod(
        AuthenticationProperties properties,
        SessionLifetimeOptions options,
        DateTimeOffset now)
    {
        if (ReadAbsoluteExpiry(properties) is not { } absoluteExpiry
            || now >= absoluteExpiry
            || properties.ExpiresUtc is not { } idleExpiry
            || now >= idleExpiry)
        {
            return false;
        }

        var renewedIdleExpiry = now + options.IdleTimeout;
        properties.ExpiresUtc = renewedIdleExpiry < absoluteExpiry ? renewedIdleExpiry : absoluteExpiry;
        return true;
    }

    public static SessionLifetimeDto Describe(
        AuthenticationProperties properties,
        SessionLifetimeOptions options,
        DateTimeOffset now)
    {
        var absoluteExpiry = ReadAbsoluteExpiry(properties)
            ?? throw new InvalidOperationException("The session ticket has no absolute deadline.");
        var idleExpiry = properties.ExpiresUtc
            ?? throw new InvalidOperationException("The session ticket has no idle deadline.");

        var absoluteSeconds = RemainingSeconds(absoluteExpiry - now);
        var idleSeconds = Math.Min(RemainingSeconds(idleExpiry - now), absoluteSeconds);
        return new SessionLifetimeDto(
            idleSeconds,
            absoluteSeconds,
            (int)options.WarningLead.TotalSeconds);
    }

    private static DateTimeOffset? ReadAbsoluteExpiry(AuthenticationProperties properties) =>
        properties.Items.TryGetValue(AbsoluteExpiresItem, out var value)
        && DateTimeOffset.TryParseExact(
            value,
            "O",
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var absoluteExpiry)
            ? absoluteExpiry
            : null;

    // Whole seconds, rounded down so the client never believes it has more time than it does.
    private static int RemainingSeconds(TimeSpan remaining) =>
        remaining <= TimeSpan.Zero ? 0 : (int)Math.Floor(remaining.TotalSeconds);
}
