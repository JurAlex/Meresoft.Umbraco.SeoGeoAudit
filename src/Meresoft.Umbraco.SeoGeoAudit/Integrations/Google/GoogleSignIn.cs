using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace Meresoft.Umbraco.SeoGeoAudit.Integrations.Google;

/// <summary>One Google sign-in in the browser: a random state and a PKCE verifier travel in a protected short-lived cookie.</summary>
internal sealed class GoogleSignIn(IDataProtectionProvider protection, string purpose, string cookie, string scope)
{
    private readonly ITimeLimitedDataProtector _protector = protection.CreateProtector(purpose).ToTimeLimitedDataProtector();

    internal sealed record Challenge(int UserId, string State, string Verifier, string RedirectUri, int? SiteId = null);

    internal IActionResult Start(HttpResponse response, string clientId, string redirectUri, int userId, int? siteId = null)
    {
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var state = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var lifetime = TimeSpan.FromMinutes(10);
        response.Cookies.Append(cookie,
            _protector.Protect(JsonSerializer.Serialize(new Challenge(userId, state, verifier, redirectUri, siteId)), lifetime),
            new CookieOptions { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax, Path = "/", MaxAge = lifetime });

        return new RedirectResult(QueryHelpers.AddQueryString("https://accounts.google.com/o/oauth2/v2/auth",
            new Dictionary<string, string?>
            {
                ["client_id"] = clientId, ["redirect_uri"] = redirectUri,
                ["scope"] = scope, ["response_type"] = "code",
                ["access_type"] = "offline", ["prompt"] = "consent", ["state"] = state,
                ["code_challenge"] = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))),
                ["code_challenge_method"] = "S256"
            }));
    }

    internal bool Pending(HttpRequest request) => request.Cookies.ContainsKey(cookie);

    /// <summary>Returns the sign-in that this user started, once, or null when the state or the user differs.</summary>
    /// <exception cref="CryptographicException">The cookie has expired or was changed.</exception>
    internal Challenge? Finish(HttpRequest request, HttpResponse response, string? state, int? userId)
    {
        var data = JsonSerializer.Deserialize<Challenge>(_protector.Unprotect(request.Cookies[cookie]!));
        if (data is null || state != data.State || userId != data.UserId) return null;
        response.Cookies.Delete(cookie, new CookieOptions { Secure = true, Path = "/" });
        return data;
    }
}
