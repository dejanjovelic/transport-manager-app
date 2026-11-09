using TransportManager.Api.Services.Dtos.Authentication;
using TransportManager.Api.Services.Dtos.Users;

namespace TransportManager.Api.Tests.Services;

public sealed class RequestDtoRedactionTests
{
    private const string Secret = "Tajna-Lozinka1!";

    public static TheoryData<object, string[]> Requests => new()
    {
        {
            new SignInRequestDto { Username = Secret, Password = Secret },
            ["Username = ***", "Password = ***"]
        },
        {
            new PasswordChangeRequestDto
            {
                CurrentPassword = Secret,
                NewPassword = Secret,
                ConfirmNewPassword = Secret
            },
            ["CurrentPassword = ***", "NewPassword = ***", "ConfirmNewPassword = ***"]
        },
        {
            new MandatoryPasswordChangeRequestDto { NewPassword = Secret, ConfirmNewPassword = Secret },
            ["NewPassword = ***", "ConfirmNewPassword = ***"]
        },
        {
            new CreateUserResponseDto(
                new UserDto("id", "novi", "Ime", "Prezime", "Operator", true, null, null, false, true, "stamp"),
                Secret),
            ["TemporaryPassword = ***", "Username = novi"]
        }
    };

    [Theory]
    [MemberData(nameof(Requests))]
    public void String_representation_never_contains_submitted_values(object request, string[] redactedMembers)
    {
        var text = request.ToString();

        Assert.NotNull(text);
        Assert.DoesNotContain(Secret, text, StringComparison.Ordinal);
        foreach (var member in redactedMembers)
        {
            Assert.Contains(member, text, StringComparison.Ordinal);
        }
    }
}
