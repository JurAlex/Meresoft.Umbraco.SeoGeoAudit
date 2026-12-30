using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Models;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Meresoft.Umbraco.SeoGeoAudit.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Web;

namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;

/// <summary>Retrieves a document variant's recent audits without loading other pages.</summary>
[Authorize(Policy = SeoGeoAuditPermissions.Read)]
[Route("umbraco/management/api/v1/seogeoaudit/page")]
public sealed class DocumentAuditController(AuditDbContext db, IUmbracoContextFactory contexts, IAuditCheckRegistry checks) : AuditControllerBase
{
    [HttpGet("{documentId}")]
    public async Task<IActionResult> Latest(string documentId, string? culture, Guid? runId, CancellationToken ct)
    {
        using var reference = contexts.EnsureUmbracoContext();
        if (reference.UmbracoContext.Content is not { } cache) return NotFound();
        var page = int.TryParse(documentId, out var id) ? await cache.GetByIdAsync(id)
            : Guid.TryParse(documentId, out var key) ? await cache.GetByIdAsync(key) : null;
        if (page == null) return NotFound();
        if (!User.CanAudit(page)) return Forbid();
        culture = string.IsNullOrWhiteSpace(culture) ? page.Cultures.Keys.FirstOrDefault() ?? "en-US" : culture;
        var root = AuditAccess.Root(page);
        var query = from row in db.AuditRunCheckResults.AsNoTracking()
                    join scope in db.Set<ResultScope>() on row.Id equals scope.ResultId
                    join run in db.VisibleRuns(User, page) on row.AuditRunId equals run.Id
                    where row.DocumentId == page.Id && scope.Culture == culture && (scope.SourceRootId ?? scope.SiteId) == root
                    select new { run.Status, IsSiteAudit = EF.Property<bool?>(run, "IsSiteAudit"), row, scope.SiteId, scope.EditorField, scope.Profile, run.Id, run.StartedAtUtc };
        // A requested run is read before the history. Otherwise a run that completes in between is reported without its history entry.
        var requested = runId == null ? null : await query.Where(x => x.Id == runId).ToListAsync(ct);
        var history = await query.Where(x => x.Status == AuditRunStatus.Completed).Select(x => new { x.Id, x.StartedAtUtc }).Distinct()
            .OrderByDescending(x => x.StartedAtUtc).ThenBy(x => x.Id).Take(20).ToListAsync(ct);
        var selected = runId ?? history.FirstOrDefault()?.Id;
        var rows = requested ?? await query.Where(x => x.Id == selected).ToListAsync(ct);
        if (runId != null && rows.Count == 0) return NotFound();
        // A page audit saves its results in two stages. Only a completed one has a score.
        var status = rows.FirstOrDefault()?.Status;
        var running = await query.Where(x => x.Status == AuditRunStatus.Running && x.IsSiteAudit == false)
            .OrderByDescending(x => x.StartedAtUtc).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        // Known only to the server that runs the audit. Another server reports the status without progress.
        AuditProgress? active = null;
        if (status == AuditRunStatus.Running && selected is { } current)
            HttpContext.RequestServices.GetRequiredService<ActiveAudits>().TryGetValue(current, out active);
        var user = HttpContext.RequestServices.GetRequiredService<IBackOfficeSecurityAccessor>().BackOfficeSecurity?.CurrentUser;
        var version = selected is { } id2 ? (await RunMetrics.GetAsync(db, id2, ct))?.Version ?? 2 : AuditScoring.CurrentVersion;
        var score = new AuditScoring(checks, version);
        if (status == AuditRunStatus.Completed) score.Add(rows.Select(x => x.row));
        var overall = score.Finish().Overall;
        return Ok(new { page.Id, culture, history, overall.HealthScore, overall.HasScore, overall.Coverage, scoreVersion = version,
            status = status?.ToString(), runningRunId = running,
            progress = active == null ? null : new { processed = active.ProcessedChecks, planned = active.PlannedChecks,
                canCancel = active.Owner == user?.Id && !active.Stop.IsCancellationRequested },
            profile = rows.Select(x => x.Profile).FirstOrDefault(name => name != null),
            results = rows.Select(row => RunResultDto.From(row.row, row.EditorField, true) with { DocumentKey = page.Key, Culture = culture, SiteId = row.SiteId, Profile = row.Profile }) });
    }
}
