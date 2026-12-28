using Meresoft.Umbraco.SeoGeoAudit.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;

/// <summary>Reports only the plugin's sanitized diagnostics to settings administrators.</summary>
[ApiController, Authorize(Policy = "BackOfficeAccess"), Authorize(Policy = SeoGeoAuditPermissions.Settings)]
[Route("umbraco/management/api/v1/seogeoaudit/health")]
[ResponseCache(NoStore = true)]
public sealed class HealthController(AuditHealthCheck check) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var result = await check.CheckHealthAsync(new HealthCheckContext(), ct);
        return Ok(new { status = result.Status.ToString(), checks = result.Data });
    }
}
