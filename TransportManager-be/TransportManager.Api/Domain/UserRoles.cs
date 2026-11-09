using System.Diagnostics.CodeAnalysis;

namespace TransportManager.Api.Domain;

public static class UserRoles
{
    public const string Administrator = "Administrator";
    public const string Operator = "Operator";
    public const string Viewer = "Viewer";

    private static readonly string[] All = [Administrator, Operator, Viewer];

    /// <summary>
    /// Finds the role whose name matches <paramref name="value"/> in any letter case and returns
    /// its canonical name.
    /// </summary>
    public static bool TryGetRole(string? value, [NotNullWhen(true)] out string? role)
    {
        var trimmed = value?.Trim();
        role = All.FirstOrDefault(candidate =>
            string.Equals(candidate, trimmed, StringComparison.OrdinalIgnoreCase));
        return role is not null;
    }

    /// <summary>
    /// An account is usable only with exactly one role. Sign-in, the session read, and
    /// administrator recovery all apply this same rule.
    /// </summary>
    public static bool TryGetSingleRole(
        IList<string> roles,
        [NotNullWhen(true)] out string? role)
    {
        role = roles.Count == 1 ? roles[0] : null;
        return role is not null;
    }
}
