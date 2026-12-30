using System.Security.Cryptography;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;
using Meresoft.Umbraco.SeoGeoAudit.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Integrations.Google;
using Meresoft.Umbraco.SeoGeoAudit.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Security;

namespace Meresoft.Umbraco.SeoGeoAudit.Integrations.BusinessProfile;

/// <summary>Connects the Business Profile location of one site. The Google grant is stored for that site only.</summary>
/// <remarks>A browser opens these pages itself, without the token that the backoffice adds to its requests, so the sign-in cookie counts as well.</remarks>
[Authorize(Policy = Backoffice.SeoGeoAuditPermissions.Integrations)]
[Authorize(AuthenticationSchemes = Constants.Security.BackOfficeAuthenticationType)]
[Route("umbraco/backoffice/seogeoaudit/business-profile")]
public sealed class BusinessProfileOAuthController(IOptions<SeoGeoAuditOptions> options, IOptions<ExternalServicesOptions> resources,
    BusinessProfileClient client, IDataProtectionProvider protection, IBackOfficeSecurityAccessor security) : AuditControllerBase
{
    // Google has no read-only scope for business profiles. The plugin only sends GET requests to them.
    private readonly GoogleSignIn _signIn = new(protection, "Meresoft.SeoGeoAudit.BusinessProfile.State.v1", "__Host-SeoGeoGbp",
        "https://www.googleapis.com/auth/business.manage");

    [HttpGet("authorize")]
    public IActionResult Authorize([FromQuery] int siteId)
    {
        if (security.BackOfficeSecurity?.CurrentUser is not { } user || !User.HasIntegrationSite(siteId))
            return Forbid();
        var settings = options.Value.Integrations.GoogleBusinessProfile;
        if (!settings.Enabled || string.IsNullOrWhiteSpace(settings.ClientId) || string.IsNullOrWhiteSpace(settings.ClientSecret))
            return BadRequest("Business Profile is not configured.");
        if (!resources.Value.HasLocation(siteId))
            return BadRequest("The site has no valid domain and Business Profile location.");
        if (!Request.IsHttps)
            return BadRequest("Use HTTPS for the OAuth callback.");
        return _signIn.Start(Response, settings.ClientId, Url.ActionLink(nameof(Callback))!, user.Id, siteId);
    }

    [HttpGet("callback")]
    public async Task<IActionResult> Callback([FromQuery] string? code, [FromQuery] string? state, CancellationToken ct)
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";
        if (!options.Value.Integrations.GoogleBusinessProfile.Enabled || string.IsNullOrWhiteSpace(code) || !_signIn.Pending(Request))
            return BadRequest("Authorization was cancelled or expired.");

        try
        {
            if (_signIn.Finish(Request, Response, state, security.BackOfficeSecurity?.CurrentUser?.Id) is not { SiteId: { } siteId } data)
                return BadRequest("Invalid authorization state.");
            // Access and mapping may have changed while the user was at Google.
            if (!User.HasIntegrationSite(siteId)) return Forbid();
            if (!resources.Value.HasLocation(siteId)) return BadRequest("The site has no valid domain and Business Profile location.");
            await client.ExchangeAsync(siteId, code, data.Verifier, data.RedirectUri, data.UserId, ct);
            return Ok("Business Profile connected.");
        }
        catch (CryptographicException)
        {
            return BadRequest("Authorization expired or invalid.");
        }
        catch (HttpRequestException)
        {
            return StatusCode(502, "Business Profile authorization failed.");
        }
    }
}
