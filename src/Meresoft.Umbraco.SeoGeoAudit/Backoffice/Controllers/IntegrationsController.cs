using System.Net;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;
using Meresoft.Umbraco.SeoGeoAudit.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Integrations.BusinessProfile;
using Meresoft.Umbraco.SeoGeoAudit.Integrations.GoogleSearchConsole;
using Meresoft.Umbraco.SeoGeoAudit.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Security;

namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;

/// <summary>Manages site credentials and runs explicitly requested, redacted connectivity checks.</summary>
[ApiController]
[Authorize(Policy = "BackOfficeAccess")]
[Authorize(Policy = SeoGeoAuditPermissions.Integrations)]
[Route("umbraco/management/api/v1/seogeoaudit/integrations")]
[ResponseCache(NoStore = true)]
public sealed class IntegrationsController(IOptions<ExternalServicesOptions> resources,
    IOptions<SeoGeoAuditOptions> options, IBackOfficeSecurityAccessor security) : ControllerBase
{
    [HttpGet("sites")]
    public IActionResult Sites() => Ok(resources.Value.Sites.Where(s => User.HasSite(s.Key))
        .Select(s => new { siteId = s.Key, s.Value.Domain }));

    [HttpPut("{siteId:int}/business-profile")]
    public async Task<IActionResult> Store(int siteId, [FromBody] string token, CancellationToken ct)
    {
        if (!User.HasSite(siteId) || security.BackOfficeSecurity?.CurrentUser is not { } user) return Forbid();
        if (!resources.Value.Sites.TryGetValue(siteId, out var target) || !BusinessProfileClient.Valid(target) ||
            string.IsNullOrWhiteSpace(token) || token.Length > SeoGeoAuditOptionsValidator.MaxCredentialLength || token.Any(char.IsWhiteSpace)) return BadRequest();
        if (resources.Value.Match($"https://{target.Domain}/")?.Key != siteId) return BadRequest();
        await HttpContext.RequestServices.GetRequiredService<BusinessProfileClient>().StoreAsync(siteId, token, user.Id, ct);
        return NoContent();
    }

    [HttpPost("{siteId:int}/test/{provider}")]
    public async Task<IActionResult> Test(int siteId, string provider, CancellationToken ct)
    {
        if (!User.HasSite(siteId)) return Forbid();
        if (!resources.Value.Sites.TryGetValue(siteId, out var target) ||
            Uri.CheckHostName(target.Domain) != UriHostNameType.Dns) return BadRequest(new { status = "unknown_site" });
        var url = $"https://{target.Domain}/";
        if (resources.Value.Match(url)?.Key != siteId) return BadRequest(new { status = "ambiguous_site" });
        var integrations = options.Value.Integrations;
        var sp = HttpContext.RequestServices;
        try
        {
            string status;
            switch (provider)
            {
                case not ("googleSearchConsole" or "pageSpeedInsights" or "googleBusinessProfile"): return BadRequest();
                case "googleSearchConsole" when integrations.GoogleSearchConsole.Enabled:
                    status = await sp.GetRequiredService<GoogleSearchConsoleClient>().PropertyAsync(url, ct) != null
                        ? "connected" : "property_denied";
                    break;
                case "googleBusinessProfile" when integrations.GoogleBusinessProfile.Enabled:
                    status = await sp.GetRequiredService<BusinessProfileClient>().GetProfileAsync(url, ct) != null
                        ? "connected" : "no_profile";
                    break;
                case "pageSpeedInsights" when integrations.PageSpeedInsights.Enabled:
                    var report = await sp.GetRequiredService<IPageSpeedInsightsClient>().GetAsync(url, "mobile", ct);
                    status = report.HasErrors ? "unavailable" : "connected";
                    break;
                default: status = "disabled"; break;
            }
            return Ok(new { status });
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return Ok(new { status = "access_denied" });
        }
        catch (Exception) { return Ok(new { status = "unavailable" }); }
    }
}
