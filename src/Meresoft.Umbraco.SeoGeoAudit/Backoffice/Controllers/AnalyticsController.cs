using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;

/// <summary>Reads stored integration measurements for an authorized site.</summary>
[ApiController, Authorize(Policy = "BackOfficeAccess")]
[Authorize(Policy = SeoGeoAuditPermissions.Read)]
[Authorize(Policy = SeoGeoAuditPermissions.Integrations)]
[ResponseCache(NoStore = true)]
[Route("umbraco/management/api/v1/seogeoaudit/analytics")]
public sealed class AnalyticsController(AuditDbContext db, IDataProtectionProvider keys) : ControllerBase
{
    private static readonly string[] PerformanceIds = ["perf.lcp", "perf.inp", "perf.cls", "perf.fcp", "perf.ttfb"];

    [HttpGet("{siteId:int}")]
    public async Task<IActionResult> Get(int siteId, CancellationToken ct, int page = 1)
    {
        if (siteId <= 0 || page < 1 || page > int.MaxValue / 20) return BadRequest();
        if (!User.HasSite(siteId)) return Forbid();
        var ids = HttpContext.RequestServices == null ? [siteId] :
            await Engine.SiteDiscovery.ReportIdsAsync(HttpContext.RequestServices, siteId, ct);
        var rows = from run in db.VisibleRuns(User)
                   join scope in db.Set<ResultScope>() on run.Id equals scope.RunId
                   join r in db.AuditRunCheckResults on scope.ResultId equals r.Id
                   where run.Status == AuditRunStatus.Completed && ids.Contains(scope.SiteId) && run.Id == r.AuditRunId
                   select new { run.Id, at = run.FinishedAtUtc ?? run.StartedAtUtc, scope.Culture,
                       r.CheckId, r.Status, r.PageUrl, r.DetailsJson, r.DocumentId };

        async Task<object?> Latest(string id)
        {
            var row = await rows.Where(x => x.CheckId == id)
                .OrderByDescending(x => x.at).ThenByDescending(x => x.Id)
                .ThenByDescending(x => x.DetailsJson != null).ThenByDescending(x => x.Status == AuditStatus.Error)
                .ThenBy(x => x.PageUrl).FirstOrDefaultAsync(ct);
            if (row == null) return null;
            var data = IntegrationEvidence.Read(keys, id, row.PageUrl, row.DetailsJson);
            var error = data == null ? row.Status == AuditStatus.Error || row.DetailsJson != null
                : data.Value.TryGetProperty("hasError", out var failed) && failed.GetBoolean();
            return new { row.at, row.PageUrl, error, data = error ? null : data };
        }

        var psi = rows.Where(x => PerformanceIds.Contains(x.CheckId));
        var last = await psi.OrderByDescending(x => x.at).ThenByDescending(x => x.Id)
            .Select(x => new { x.Id, x.at }).FirstOrDefaultAsync(ct);
        object? performance = null;
        if (last != null)
        {
            var pages = psi.Where(x => x.Id == last.Id)
                .GroupBy(x => new { x.PageUrl, x.Culture, x.DocumentId })
                .Select(g => new { g.Key.PageUrl, g.Key.Culture, g.Key.DocumentId,
                    details = g.Max(x => x.DetailsJson), error = g.Any(x => x.Status == AuditStatus.Error) });
            var total = await pages.CountAsync(ct);
            var batch = await pages.OrderBy(x => x.PageUrl).ThenBy(x => x.Culture).ThenBy(x => x.DocumentId)
                .Skip((page - 1) * 20).Take(20).ToListAsync(ct);
            var items = batch.Select(x =>
            {
                var metrics = Parse(x.details);
                return new { x.PageUrl, x.Culture, metrics, error = x.error || x.details != null && metrics == null };
            });
            performance = new { last.at, total, items };
        }
        return Ok(new
        {
            search = await Latest("geo.ai-visibility.gsc"), profile = await Latest("geo.nap.gbp"),
            performance
        });
    }

    private static object? Parse(string? json)
    {
        if (json == null) return null;
        try
        {
            var pair = JsonSerializer.Deserialize<Dictionary<string, PsiResult?>>(json);
            if (pair?["mobile"] is not { } mobile || pair["desktop"] is not { } desktop) return null;
            return new { mobile = mobile with { ErrorMessage = null }, desktop = desktop with { ErrorMessage = null } };
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException) { return null; }
    }
}
