using System.Security.Cryptography;
using Google.Apis.SearchConsole.v1;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;
using Meresoft.Umbraco.SeoGeoAudit.Integrations.Google;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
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
    private readonly GoogleSignIn _signIn = new(protection, "Meresoft.SeoGeoAudit.Gsc.State.v1", "__Host-SeoGeoGsc",
        SearchConsoleService.Scope.WebmastersReadonly);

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
        return _signIn.Start(Response, settings.ClientId, Url.ActionLink(nameof(Callback))!, user.Id);
    }

    [HttpGet("callback")]
    public async Task<IActionResult> Callback([FromQuery] string? code, [FromQuery] string? state, CancellationToken ct)
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";
        if (!options.Value.Integrations.GoogleSearchConsole.Enabled || string.IsNullOrWhiteSpace(code) || !_signIn.Pending(Request))
            return BadRequest("Authorization was cancelled or expired.");

        try
        {
            if (_signIn.Finish(Request, Response, state, security.BackOfficeSecurity?.CurrentUser?.Id) is not { } data)
                return BadRequest("Invalid authorization state.");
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
