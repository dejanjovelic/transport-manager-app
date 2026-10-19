using Microsoft.AspNetCore.Authentication;
using TransportManager.Api.Services;
using TransportManager.Api.Services.Models;

namespace TransportManager.Api.Tests.Services;

public sealed class SessionLifetimeRulesTests
{
    private static readonly DateTimeOffset SignedInAt = new(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly SessionLifetimeOptions Options = new();

    [Fact]
    public void Remaining_seconds_are_rounded_down()
    {
        var properties = SessionLifetime.CreateSignInProperties(Options, SignedInAt);

        var lifetime = SessionLifetime.Describe(properties, Options, SignedInAt.AddMilliseconds(500));

        Assert.Equal(30 * 60 - 1, lifetime.IdleExpiresInSeconds);
        Assert.Equal(8 * 60 * 60 - 1, lifetime.AbsoluteExpiresInSeconds);
        Assert.Equal(5 * 60, lifetime.WarningLeadSeconds);
    }

    [Fact]
    public void Remaining_seconds_never_go_below_zero()
    {
        var properties = SessionLifetime.CreateSignInProperties(Options, SignedInAt);

        var lifetime = SessionLifetime.Describe(properties, Options, SignedInAt.AddHours(9));

        Assert.Equal(0, lifetime.IdleExpiresInSeconds);
        Assert.Equal(0, lifetime.AbsoluteExpiresInSeconds);
    }

    [Fact]
    public void Idle_time_is_never_reported_beyond_the_absolute_deadline()
    {
        var properties = SessionLifetime.CreateSignInProperties(Options, SignedInAt);
        // A ticket whose idle deadline lies past the absolute one is reported capped.
        properties.ExpiresUtc = SignedInAt.AddHours(9);

        var lifetime = SessionLifetime.Describe(properties, Options, SignedInAt.AddHours(7));

        Assert.Equal(60 * 60, lifetime.AbsoluteExpiresInSeconds);
        Assert.Equal(60 * 60, lifetime.IdleExpiresInSeconds);
    }

    [Fact]
    public void Renewal_is_capped_at_the_absolute_deadline()
    {
        var properties = SessionLifetime.CreateSignInProperties(Options, SignedInAt);
        var now = SignedInAt.AddHours(8).AddMinutes(-10);
        properties.ExpiresUtc = now.AddMinutes(1);

        Assert.True(SessionLifetime.TryRenewIdlePeriod(properties, Options, now));

        Assert.Equal(SignedInAt.AddHours(8), properties.ExpiresUtc);
    }

    [Fact]
    public void Expired_ticket_is_not_renewed()
    {
        var properties = SessionLifetime.CreateSignInProperties(Options, SignedInAt);
        var expiry = properties.ExpiresUtc;

        Assert.False(SessionLifetime.TryRenewIdlePeriod(properties, Options, SignedInAt.AddMinutes(30)));

        Assert.Equal(expiry, properties.ExpiresUtc);
    }

    [Fact]
    public void Ticket_past_or_without_an_absolute_deadline_is_outside_its_lifetime()
    {
        var properties = SessionLifetime.CreateSignInProperties(Options, SignedInAt);

        Assert.True(SessionLifetime.IsWithinAbsoluteLifetime(properties, SignedInAt.AddHours(8).AddTicks(-1)));
        Assert.False(SessionLifetime.IsWithinAbsoluteLifetime(properties, SignedInAt.AddHours(8)));
        Assert.False(SessionLifetime.IsWithinAbsoluteLifetime(new AuthenticationProperties(), SignedInAt));
        Assert.False(SessionLifetime.TryRenewIdlePeriod(
            new AuthenticationProperties { ExpiresUtc = SignedInAt.AddMinutes(30) },
            Options,
            SignedInAt));
    }
}
