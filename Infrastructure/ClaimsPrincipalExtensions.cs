using System.Security.Claims;
using e_commerce.Models.DTOs.Auth;

namespace e_commerce.Infrastructure;

public static class ClaimsPrincipalExtensions
{
    // True when the logged-in user's token carries this permission (from a role or given directly)
    public static bool HasPermission(this ClaimsPrincipal user, string permission) =>
        user.HasClaim(Permissions.ClaimType, permission);

    // The user id ("sub" claim), or null when not logged in
    public static Guid? GetUserId(this ClaimsPrincipal user)
    {
        var value = user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out var id) ? id : null;
    }
}
