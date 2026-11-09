using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using TransportManager.Api.Domain;
using TransportManager.Api.Services;
using TransportManager.Api.Tests.Infrastructure;

namespace TransportManager.Api.Tests.Services;

public sealed class TemporaryPasswordGeneratorTests
{
    private const int Samples = 10_000;
    private static readonly char[] LookAlikes = ['0', 'O', '1', 'l', 'I'];

    [Fact]
    public void Every_password_has_12_look_alike_free_characters_with_each_required_class()
    {
        var generator = new TemporaryPasswordGenerator();
        var allowed = TemporaryPasswordGenerator.UpperCase
            + TemporaryPasswordGenerator.LowerCase
            + TemporaryPasswordGenerator.Digits
            + TemporaryPasswordGenerator.Specials;
        var passwords = new HashSet<string>(StringComparer.Ordinal);

        for (var sample = 0; sample < Samples; sample++)
        {
            var password = generator.Generate();
            passwords.Add(password);

            Assert.Equal(12, password.Length);
            Assert.All(password, character => Assert.Contains(character, allowed));
            Assert.Equal(-1, password.IndexOfAny(LookAlikes));
            Assert.Contains(password, character => character is >= 'A' and <= 'Z');
            Assert.Contains(password, character => character is >= 'a' and <= 'z');
            Assert.Contains(password, char.IsAsciiDigit);
            Assert.Contains(password, character => !char.IsAsciiLetterOrDigit(character));
        }

        // A random source: no repeats across the sample.
        Assert.Equal(Samples, passwords.Count);
    }

    [Fact]
    public void Character_sets_exclude_look_alikes_and_cover_every_other_letter_and_digit()
    {
        var all = TemporaryPasswordGenerator.UpperCase
            + TemporaryPasswordGenerator.LowerCase
            + TemporaryPasswordGenerator.Digits;
        var expected = Enumerable.Range('A', 26)
            .Concat(Enumerable.Range('a', 26))
            .Concat(Enumerable.Range('0', 10))
            .Select(code => (char)code)
            .Except(LookAlikes);

        Assert.Equal(expected.Order(), all.Order());
        Assert.All(TemporaryPasswordGenerator.Specials, character => Assert.False(char.IsAsciiLetterOrDigit(character)));
    }

    [Fact]
    public async Task Generated_passwords_satisfy_the_configured_identity_password_policy()
    {
        await using var environment = await TestEnvironment.CreateAsync();
        var userManager = environment.Services.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = "politika", FirstName = "Ime", LastName = "Prezime" };
        var generator = environment.Services.GetRequiredService<TemporaryPasswordGenerator>();

        for (var sample = 0; sample < 1_000; sample++)
        {
            var password = generator.Generate();
            foreach (var validator in userManager.PasswordValidators)
            {
                var result = await validator.ValidateAsync(userManager, user, password);
                Assert.True(result.Succeeded, string.Join(", ", result.Errors.Select(error => error.Code)));
            }
        }
    }
}
