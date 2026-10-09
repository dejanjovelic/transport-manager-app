namespace TransportManager.Api.Startup;

public static class AuthenticationPolicies
{
    public const string RecognizedSession = "RecognizedSession";
    public const string NormalSession = "NormalSession";
    public const string RestrictedSession = "RestrictedSession";
}

public static class AuthenticationClaimTypes
{
    public const string RequiresPasswordChange = "transport_manager:requires_password_change";
}
