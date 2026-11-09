using System.Security.Cryptography;

namespace TransportManager.Api.Services;

/// <summary>
/// Generates temporary passwords for administrator account creation: 12 characters from a set
/// without look-alike characters (no 0/O, 1/l/I), with at least one character of each class the
/// password policy requires (upper case, lower case, digit, special character).
/// </summary>
public sealed class TemporaryPasswordGenerator
{
    public const int Length = 12;

    public const string UpperCase = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    public const string LowerCase = "abcdefghijkmnopqrstuvwxyz";
    public const string Digits = "23456789";
    public const string Specials = "!#$%&*+-=?@";

    private static readonly string[] Classes = [UpperCase, LowerCase, Digits, Specials];
    private static readonly string AllCharacters = string.Concat(Classes);

    public string Generate()
    {
        var characters = new char[Length];

        // One character from each required class, then the rest from the whole set.
        for (var index = 0; index < Classes.Length; index++)
        {
            characters[index] = Pick(Classes[index]);
        }

        for (var index = Classes.Length; index < Length; index++)
        {
            characters[index] = Pick(AllCharacters);
        }

        // Fisher-Yates, so the guaranteed characters are not always at the start.
        for (var index = Length - 1; index > 0; index--)
        {
            var swap = RandomNumberGenerator.GetInt32(index + 1);
            (characters[index], characters[swap]) = (characters[swap], characters[index]);
        }

        return new string(characters);
    }

    private static char Pick(string set) => set[RandomNumberGenerator.GetInt32(set.Length)];
}
