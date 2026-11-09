using Microsoft.AspNetCore.Identity;
using TransportManager.Api.Services.Validation;

namespace TransportManager.Api.Tests.Services;

public sealed class UserFieldRulesTests
{
    [Theory]
    // The cases agreed for the email rule (docs/DESIGN.md).
    [InlineData("a@", false)]
    [InlineData("@b", false)]
    [InlineData("a b@c.rs", false)]
    [InlineData("Ana <a@b.rs>", false)]
    [InlineData("ana@firma", false)]
    [InlineData("ana@firma.", false)]
    [InlineData("ana@firma.rs", true)]
    // A dot as the domain's first character, and surrounding whitespace that is trimmed.
    [InlineData("ana@.firma", false)]
    [InlineData("  ana@firma.rs  ", true)]
    // Blank values are left to the required check; email is optional.
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData(null, true)]
    public void Email_rule(string? value, bool valid)
    {
        Assert.Equal(valid, new EmailFormatAttribute().IsValid(value));
    }

    [Fact]
    public void Username_characters_are_identity_defaults()
    {
        Assert.Equal(UserFieldLimits.UsernameCharacters, new UserOptions().AllowedUserNameCharacters);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData(" \t\r\n ", null)]
    [InlineData("064 123 4567", "064 123 4567")]
    [InlineData("  064   123\t 4567  ", "064 123 4567")]
    public void Phone_number_whitespace_is_trimmed_and_collapsed(string? value, string? expected)
    {
        Assert.Equal(expected, UserFieldNormalization.NormalizePhoneNumber(value));
    }

    [Theory]
    [InlineData("administrator", true)]
    [InlineData(" Viewer ", true)]
    [InlineData("OPERATOR", true)]
    [InlineData("Admin", false)]
    [InlineData("Operater", false)]
    public void Role_names_match_in_any_letter_case(string value, bool valid)
    {
        Assert.Equal(valid, new UserRoleAttribute().IsValid(value));
    }
}
