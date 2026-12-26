using System.Text;

namespace TransportManager.Api.Domain;

/// <summary>
/// The Unicode form in which names are stored and compared (docs/DESIGN.md, "Letters in one form").
/// </summary>
public static class UnicodeText
{
    /// <summary>
    /// The text with each letter and its separate accent joined into one character (Unicode NFC):
    /// <c>S</c> followed by U+030C becomes <c>Š</c>. Text that .NET cannot convert, because it
    /// contains U+FFFE or half of a surrogate pair, is returned unchanged.
    /// </summary>
    public static string Compose(string text)
    {
        try
        {
            return text.Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            return text;
        }
    }
}
