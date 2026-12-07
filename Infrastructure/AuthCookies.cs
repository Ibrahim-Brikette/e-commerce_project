using e_commerce.DTOs.Auth;
using Microsoft.IdentityModel.JsonWebTokens;

namespace e_commerce.Infrastructure;

// The two login cookies of the hybrid app. Both are HttpOnly (JavaScript cannot read them), Secure (HTTPS only)
// and SameSite=Lax, and both are sent with every request to this site.
// Lax (not Strict): when another site sends the browser here with a normal link or redirect, the customer stays
// logged in. That is needed when Stripe sends the customer back after paying. Other sites still cannot send
// these cookies with a form POST, fetch or image, and every form here also has an anti-forgery token.
//   accessToken   the JWT, short-lived (15 min); read by the JWT setup when there is no "Authorization: Bearer" header
//   refreshToken  long-lived (7 days); used by AuthCookieRefreshMiddleware to get new tokens automatically
// Bruno and mobile apps can still use the access token from the login JSON with a Bearer header.
public static class AuthCookies
{
    public const string AccessToken = "accessToken";
    public const string RefreshToken = "refreshToken";

    // Before the hybrid setup the refresh cookie was limited to /api/auth: such old cookies are removed
    private const string LegacyRefreshPath = "/api/auth";

    public static void Set(HttpResponse response, AuthTokensDto tokens)
    {
        response.Cookies.Append(AccessToken, tokens.AccessToken,
            Options(ReadExpiry(tokens.AccessToken) ?? DateTime.UtcNow.AddMinutes(15)));
        response.Cookies.Append(RefreshToken, tokens.RefreshToken, Options(tokens.RefreshTokenExpiresUtc));
        response.Cookies.Delete(RefreshToken, Options(null, LegacyRefreshPath));
    }

    public static void Clear(HttpResponse response)
    {
        response.Cookies.Delete(AccessToken, Options(null));
        response.Cookies.Delete(RefreshToken, Options(null));
        response.Cookies.Delete(RefreshToken, Options(null, LegacyRefreshPath));
    }

    // When the JWT stops being valid (null if it cannot be read)
    public static DateTime? ReadExpiry(string? jwt)
    {
        if (string.IsNullOrWhiteSpace(jwt)) return null;
        try { return new JsonWebToken(jwt).ValidTo; }
        catch { return null; }
    }

    private static CookieOptions Options(DateTime? expiresUtc, string path = "/") => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Lax,
        Path = path,
        Expires = expiresUtc.HasValue ? new DateTimeOffset(DateTime.SpecifyKind(expiresUtc.Value, DateTimeKind.Utc)) : null,
        IsEssential = true
    };
}
