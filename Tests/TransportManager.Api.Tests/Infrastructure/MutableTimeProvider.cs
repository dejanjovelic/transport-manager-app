namespace TransportManager.Api.Tests.Infrastructure;

/// <param name="localTimeZone">The server's local time zone; null keeps the machine's own.</param>
internal sealed class MutableTimeProvider(DateTimeOffset utcNow, TimeZoneInfo? localTimeZone = null) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => utcNow;

    public override TimeZoneInfo LocalTimeZone => localTimeZone ?? base.LocalTimeZone;

    public void Advance(TimeSpan duration) => utcNow = utcNow.Add(duration);
}
