using System.ComponentModel.DataAnnotations;

namespace TransportManager.Api.Services.Dtos.Authentication;

public sealed record SignInRequestDto(
    [Required] string Username,
    [Required] string Password);
