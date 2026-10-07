using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using TransportManager.Api.Domain;
using TransportManager.Api.Startup;

namespace TransportManager.Api.Services;

public sealed class AuthenticationClaimsPrincipalFactory(
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole> roleManager,
    IOptions<IdentityOptions> optionsAccessor)
    : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole>(
        userManager,
        roleManager,
        optionsAccessor)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim(
            AuthenticationClaimTypes.RequiresPasswordChange,
            user.MustChangePassword ? bool.TrueString : bool.FalseString));
        return identity;
    }
}
