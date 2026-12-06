using e_commerce.DTOs.Auth;
using e_commerce.Services;
using e_commerce.Services.Auth;
using Microsoft.Extensions.Caching.Memory;

namespace e_commerce.Infrastructure;

// Keeps a browser logged in without any JavaScript.
// Before authentication runs, if the request has no "Authorization" header, a refreshToken cookie,
// and an access token cookie that is missing or expires within 30 seconds:
//   1. the refresh token is exchanged for new tokens (AuthService.RefreshAsync: rotation + reuse detection)
//   2. the new tokens are written to the cookies of this response
//   3. the new access token is used for THIS request too (HttpContext.Items), so the page loads logged in
// If the refresh fails (expired, revoked, banned...), both cookies are removed: the user must log in again.
//
// Several requests can arrive at once with the same expired cookies (a page and its AJAX calls).
// Rotating the same refresh token twice would look like token theft and end every session, so refreshes are
// done one at a time and the result is kept 30 seconds: parallel requests with the same old token get the same new tokens.
public class AuthCookieRefreshMiddleware
{
    private static readonly SemaphoreSlim RefreshLock = new(1, 1);
    private static readonly TimeSpan RefreshBeforeExpiry = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ShareResultFor = TimeSpan.FromSeconds(30);

    private readonly RequestDelegate _next;
    private readonly IMemoryCache _cache;
    private readonly ILogger<AuthCookieRefreshMiddleware> _logger;

    public AuthCookieRefreshMiddleware(RequestDelegate next, IMemoryCache cache, ILogger<AuthCookieRefreshMiddleware> logger)
    {
        _next = next;
        _cache = cache;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (ShouldCheck(context))
        {
            var refreshToken = context.Request.Cookies[AuthCookies.RefreshToken];
            var accessToken = context.Request.Cookies[AuthCookies.AccessToken];

            if (!string.IsNullOrEmpty(refreshToken) && ExpiresSoon(accessToken))
            {
                var tokens = await RefreshOnceAsync(context, refreshToken);
                if (tokens is not null)
                {
                    AuthCookies.Set(context.Response, tokens);
                    context.Items[AuthCookies.AccessToken] = tokens.AccessToken;
                }
                else
                {
                    AuthCookies.Clear(context.Response);
                }
            }
        }

        await _next(context);
    }

    // Only browser requests that rely on cookies, and not the auth endpoints (they manage cookies themselves)
    // nor static files (photos, css, js): no database work for those.
    private static bool ShouldCheck(HttpContext context)
    {
        if (context.Request.Headers.ContainsKey("Authorization")) return false;

        var path = context.Request.Path;
        if (path.StartsWithSegments("/api/auth")) return false;
        if (path.StartsWithSegments("/uploads") || path.StartsWithSegments("/lib")
            || path.StartsWithSegments("/css") || path.StartsWithSegments("/js")) return false;

        var lastSegment = path.Value?.Split('/').LastOrDefault() ?? string.Empty;
        return !lastSegment.Contains('.');   // favicon.ico, *.css, *.png...
    }

    private static bool ExpiresSoon(string? accessToken)
    {
        var expiry = AuthCookies.ReadExpiry(accessToken);
        return expiry is null || expiry.Value <= DateTime.UtcNow.Add(RefreshBeforeExpiry);
    }

    private async Task<AuthTokensDto?> RefreshOnceAsync(HttpContext context, string refreshToken)
    {
        var tokenService = context.RequestServices.GetRequiredService<ITokenService>();
        var cacheKey = "auth-refresh:" + tokenService.HashToken(refreshToken);

        if (_cache.TryGetValue(cacheKey, out AuthTokensDto? shared)) return shared;

        await RefreshLock.WaitAsync(context.RequestAborted);
        try
        {
            // Another request may have refreshed this token while we were waiting
            if (_cache.TryGetValue(cacheKey, out shared)) return shared;

            var authService = context.RequestServices.GetRequiredService<IAuthService>();
            var result = await authService.RefreshAsync(refreshToken);
            if (!result.Succeeded || result.Data is null)
            {
                _logger.LogInformation("Automatic token refresh failed: {Message}", result.Message);
                return null;
            }

            _cache.Set(cacheKey, result.Data, ShareResultFor);
            return result.Data;
        }
        finally
        {
            RefreshLock.Release();
        }
    }
}
