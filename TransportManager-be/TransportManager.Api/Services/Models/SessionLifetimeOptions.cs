namespace TransportManager.Api.Services.Models;

/// <summary>
/// Session lifetime limits. The defaults are the confirmed product rules; configured values
/// from the <see cref="SectionName"/> section are honoured only in the Development environment,
/// where shorter durations make manual verification practical.
/// </summary>
public sealed class SessionLifetimeOptions
{
    public const string SectionName = "SessionLifetime";

    public TimeSpan IdleTimeout { get; set; } = TimeSpan.FromMinutes(30);

    public TimeSpan AbsoluteLifetime { get; set; } = TimeSpan.FromHours(8);

    public TimeSpan WarningLead { get; set; } = TimeSpan.FromMinutes(5);

    public bool IsValid() =>
        WarningLead > TimeSpan.Zero
        && WarningLead < IdleTimeout
        && IdleTimeout < AbsoluteLifetime;
}
