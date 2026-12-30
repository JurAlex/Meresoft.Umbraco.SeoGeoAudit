using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Google.Apis.SearchConsole.v1;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Security;

namespace Meresoft.Umbraco.SeoGeoAudit.Integrations.GoogleSearchConsole;

/// <summary>Connects Search Console. Administrators only: one Google grant serves every site of the installation.</summary>
/// <remarks>A browser opens these pages itself, without the token that the backoffice adds to its requests, so the sign-in cookie counts as well.</remarks>
[Authorize(Policy = Backoffice.SeoGeoAuditPermissions.Integrations)]
[Authorize(Roles = Constants.Security.AdminGroupAlias)]
[Authorize(AuthenticationSchemes = Constants.Security.BackOfficeAuthenticationType)]
[Route("umbraco/backoffice/seogeoaudit/gsc")]
public sealed class GscOAuthController(IOptions<SeoGeoAuditOptions> options, GoogleSearchConsoleClient client,
    IDataProtectionProvider protection, IBackOfficeSecurityAccessor security) : AuditControllerBase
{
    private const string Cookie = "__Host-SeoGeoGsc";
    private readonly ITimeLimitedDataProtector _protector =
        protection.CreateProtector("Meresoft.SeoGeoAudit.Gsc.State.v1").ToTimeLimitedDataProtector();

    private sealed record ChallengeData(int UserId, string State, string Verifier, string RedirectUri);

    [HttpGet("authorize")]
    public IActionResult Authorize()
    {
        var settings = options.Value.Integrations.GoogleSearchConsole;
        if (!settings.Enabled || string.IsNullOrWhiteSpace(settings.ClientId) ||
            string.IsNullOrWhiteSpace(settings.ClientSecret))
            return BadRequest("Search Console is not configured.");
        if (security.BackOfficeSecurity?.CurrentUser is not { } user)
            return Forbid();
        if (!Request.IsHttps)
            return BadRequest("Use HTTPS for the OAuth callback.");

        var redirectUri = Url.ActionLink(nameof(Callback))!;
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var state = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var data = new ChallengeData(user.Id, state, verifier, redirectUri);
        var lifetime = TimeSpan.FromMinutes(10);
        Response.Cookies.Append(Cookie, _protector.Protect(JsonSerializer.Serialize(data), lifetime),
            new CookieOptions { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax, Path = "/", MaxAge = lifetime });

        return Redirect(QueryHelpers.AddQueryString("https://accounts.google.com/o/oauth2/v2/auth",
            new Dictionary<string, string?>
            {
                ["client_id"] = settings.ClientId, ["redirect_uri"] = redirectUri,
                ["scope"] = SearchConsoleService.Scope.WebmastersReadonly, ["response_type"] = "code",
                ["access_type"] = "offline", ["prompt"] = "consent", ["state"] = state,
                ["code_challenge"] = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))),
                ["code_challenge_method"] = "S256"
            }));
    }

    [HttpGet("callback")]
    public async Task<IActionResult> Callback([FromQuery] string? code, [FromQuery] string? state, CancellationToken ct)
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";
        if (!options.Value.Integrations.GoogleSearchConsole.Enabled || string.IsNullOrWhiteSpace(code) ||
            !Request.Cookies.TryGetValue(Cookie, out var cookie))
            return BadRequest("Authorization was cancelled or expired.");

        try
        {
            var data = JsonSerializer.Deserialize<ChallengeData>(_protector.Unprotect(cookie));
            if (data is null || state != data.State || security.BackOfficeSecurity?.CurrentUser?.Id != data.UserId)
                return BadRequest("Invalid authorization state.");

            Response.Cookies.Delete(Cookie, new CookieOptions { Secure = true, Path = "/" });
            await client.ExchangeAsync(code, data.Verifier, data.RedirectUri, data.UserId, ct);
            return Ok("Search Console connected.");
        }
        catch (CryptographicException)
        {
            return BadRequest("Authorization expired or invalid.");
        }
        catch (HttpRequestException)
        {
            return StatusCode(502, "Search Console authorization failed.");
        }
    }
}
