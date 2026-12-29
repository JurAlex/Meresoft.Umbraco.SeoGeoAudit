using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Models;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Meresoft.Umbraco.SeoGeoAudit.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Umbraco.Cms.Core.Services;

namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;

/// <summary>Findings of a run grouped by problem.</summary>
[ApiController]
[Authorize(Policy = "BackOfficeAccess")]
[Route("umbraco/management/api/v1/seogeoaudit/runs/{runId:guid}/problems")]
public sealed class ProblemsController(AuditDbContext db, ITemplateService templates) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = SeoGeoAuditPermissions.Read)]
    public async Task<ActionResult<ProblemsResponse>> Get(Guid runId, CancellationToken ct, int? siteId = null,
        [FromQuery] AuditCategory[]? categories = null, string? url = null, AuditSeverity? severity = null)
    {
        if (categories?.Any(c => !Enum.IsDefined(c)) == true) return BadRequest("Invalid result filter.");
        if (!await db.VisibleRuns(User).AnyAsync(r => r.Id == runId, ct)) return NotFound();
        var query = db.AuditRunCheckResults.AsNoTracking().Where(r => r.AuditRunId == runId);
        if (siteId is int selected)
        {
            if (!User.HasSite(selected)) return Forbid();
            var roots = await SiteDiscovery.ReportIdsAsync(HttpContext.RequestServices, selected, ct);
            query = query.Where(r => db.Set<ResultScope>().Any(s => s.ResultId == r.Id && s.RunId == runId && roots.Contains(s.SiteId)));
        }
        if (categories is { Length: > 0 }) query = query.Where(r => categories.Contains(r.Category));
        if (!string.IsNullOrEmpty(url)) query = query.Where(r => r.PageUrl != null && r.PageUrl.Contains(url));
        return new ProblemsResponse(await ProblemReport.LoadAsync(db, query, severity,
            async id => (await templates.GetAsync(id))?.Name, ct));
    }
}
