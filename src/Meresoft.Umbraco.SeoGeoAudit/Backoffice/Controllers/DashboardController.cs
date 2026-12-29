using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Models;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Meresoft.Umbraco.SeoGeoAudit.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;

/// <summary>Aggregates the selected results without starting another audit.</summary>
[ApiController, Authorize(Policy = "BackOfficeAccess"), Authorize(Policy = SeoGeoAuditPermissions.Read)]
[Route("umbraco/management/api/v1/seogeoaudit/dashboard")]
[ResponseCache(NoStore = true)]
public sealed class DashboardController(AuditDbContext db, IAuditCheckRegistry registry) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] AuditCategory[] categories, CancellationToken ct, int? siteId = null)
    {
        if (categories.Length == 0 || categories.Any(c => !Enum.IsDefined(c))) return BadRequest();
        if (!User.HasSite(siteId)) return Forbid();
        var sitesByRoot = (await SiteDiscovery.ReadAsync(HttpContext.RequestServices, ct))
            .SelectMany(site => site.Ids.Select(root => (Root: root, Site: site.Id)))
            .ToDictionary(x => x.Root, x => x.Site);
        var rows = db.AuditRunCheckResults.AsNoTracking().Where(r => categories.Contains(r.Category));
        if (siteId is int selected)
        {
            var idsForSite = sitesByRoot.Where(x => x.Value == selected).Select(x => x.Key).Append(selected).Distinct().ToArray();
            rows = rows.Where(r => db.Set<ResultScope>().Any(s =>
                s.ResultId == r.Id && s.RunId == r.AuditRunId && idsForSite.Contains(s.SiteId)));
        }
        var runs = await db.VisibleRuns(User).SiteAudits().Where(run => run.Status == AuditRunStatus.Completed &&
            (rows.Any(r => r.AuditRunId == run.Id) || run.TotalChecks == 0 && run.SiteId == siteId))
            .OrderByDescending(r => r.FinishedAtUtc).ThenBy(r => r.Id).Take(30).ToListAsync(ct);
        var ids = runs.Select(run => run.Id).ToArray();
        var original = await RunMetrics.LoadAsync(db, ids, ct);
        var scoped = from row in rows
                     join scope in db.Set<ResultScope>() on row.Id equals scope.ResultId into matches
                     from scope in matches.DefaultIfEmpty()
                     select new { row, Culture = scope == null ? null : scope.Culture, SiteId = scope == null ? (int?)null : scope.SiteId };
        var groups = await scoped.Where(x => ids.Contains(x.row.AuditRunId))
            .GroupBy(x => new { x.row.AuditRunId, x.SiteId, x.Culture, x.row.CheckId, x.row.Category, x.row.Severity, x.row.Status })
            .Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var scores = runs.ToDictionary(r => r.Id, r => Scoring(r.Id));
        // Runs without stored metrics predate v2, but their parts have always been shown with v2 rules.
        AuditScoring Scoring(Guid run) => new(registry, original.GetValueOrDefault(run)?.Version ?? 2);
        var bySite = new Dictionary<(int Site, Guid Run), AuditScoring>();
        foreach (var group in groups)
        {
            var key = group.Key;
            var row = new AuditRunCheckResult
            {
                CheckId = key.CheckId, Category = key.Category, Severity = key.Severity, Status = key.Status
            };
            scores[key.AuditRunId].Add(row, group.Count);
            if (key.SiteId is int root && sitesByRoot.TryGetValue(root, out var site))
            {
                var index = (site, key.AuditRunId);
                if (!bySite.TryGetValue(index, out var score))
                    bySite[index] = score = Scoring(key.AuditRunId);
                score.Add(row, group.Count);
            }
        }
        ScoreBlocker[] Blockers(Guid run, int site) => original.GetValueOrDefault(run)?.Blockers
            .Where(b => b.SiteId == site || sitesByRoot.GetValueOrDefault(b.SiteId) == site).ToArray() ?? [];
        // Compare the same set of checks and assessed counts within each site and language.
        var signatures = groups.GroupBy(g => g.Key.AuditRunId).ToDictionary(g => g.Key, g => g
            .GroupBy(x => (x.Key.SiteId, x.Key.Culture, x.Key.CheckId, x.Key.Severity,
                Assessed: x.Key.Status is AuditStatus.Passed or AuditStatus.Failed))
            .ToDictionary(x => x.Key, x => x.Sum(v => v.Count)));
        int Version(Guid run) => original.GetValueOrDefault(run)?.Version ?? 1;
        Guid? Previous(AuditRun current, int? site)
        {
            if (current.ErrorMessage != null || !signatures.TryGetValue(current.Id, out var signature)) return null;
            bool Included(int? root) => site == null || root is int id && sitesByRoot.GetValueOrDefault(id) == site;
            var expected = signature.Where(p => Included(p.Key.SiteId)).ToArray();
            if (!expected.Any(p => p.Key.Assessed)) return null;
            foreach (var other in runs.SkipWhile(r => r.Id != current.Id).Skip(1))
            {
                if (other.ErrorMessage != null || Version(other.Id) != Version(current.Id) || other.Culture != current.Culture ||
                    !signatures.TryGetValue(other.Id, out var candidate)) continue;
                if (candidate.Keys.Count(k => Included(k.SiteId)) == expected.Length &&
                    expected.All(p => candidate.GetValueOrDefault(p.Key) == p.Value)) return other.Id;
            }
            return null;
        }
        var sites = bySite.Keys.Select(k => k.Site).Distinct().Order().Select(site => new
        {
            siteId = site,
            items = runs.Where(r => bySite.ContainsKey((site, r.Id))).Select(r =>
            {
                var scoring = bySite[(site, r.Id)];
                scoring.Limit(Blockers(r.Id, site), true);
                var metrics = scoring.Finish();
                var score = metrics.Overall;
                return new { r.Id, r.StartedAtUtc, score.HealthScore, score.HasScore, scoreVersion = metrics.Version, metrics.Blockers,
                    priorityCounts = RunDetailDto.Counts(metrics), score.Coverage, truncated = r.ErrorMessage != null,
                    comparableRunId = Previous(r,site) };
            })
        });
        var items = runs.Select(run =>
        {
            var scoring = scores[run.Id];
            if (siteId is int filter) scoring.Limit(Blockers(run.Id, filter), true);
            else if (original.GetValueOrDefault(run.Id) is { } stored) scoring.Limit(stored.Blockers, stored.Capped);
            var metrics = scoring.Finish();
            var score = metrics.Overall;
            var count = score.Passed + score.Failed + score.Skipped + score.Errors;
            if (count == run.TotalChecks) return RunDetailDto.From(run, original.GetValueOrDefault(run.Id)) with { ComparableRunId = Previous(run,null), PriorityCounts = RunDetailDto.Counts(metrics) };
            var legacy = !original.ContainsKey(run.Id);
            return RunDetailDto.From(run, legacy ? null : metrics) with
            {
                ComparableRunId = Previous(run,null), PriorityCounts = RunDetailDto.Counts(metrics), SiteId = siteId, TotalChecks = count, PassedChecks = score.Passed, FailedChecks = score.Failed,
                HealthScore = legacy ? AuditScoring.Percent(score.Passed, count) : score.HealthScore
            };
        }).ToArray();
        var latest = ids.FirstOrDefault();
        var failures = rows.Where(r => r.AuditRunId == latest && r.Status == AuditStatus.Failed);
        var problems = await failures.GroupBy(r => r.CheckId).Select(g => new { name = g.Key, count = g.Count() })
            .OrderByDescending(x => x.count).ThenBy(x => x.name).Take(10).ToArrayAsync(ct);
        var pages = await failures.Where(r => r.DocumentId != null && r.PageUrl != null).GroupBy(r => r.PageUrl)
            .Select(g => new { name = g.Key, count = g.Count() })
            .OrderByDescending(x => x.count).ThenBy(x => x.name).Take(10).ToArrayAsync(ct);
        var pageCount = siteId == null
            ? await db.AuditRuns.Where(r => r.Id == latest).Select(r => EF.Property<int?>(r, "ProcessedPages")).FirstOrDefaultAsync(ct)
            : null;
        pageCount ??= await scoped.Where(x => x.row.AuditRunId == latest && x.row.DocumentId != null)
            .Select(x => new { x.SiteId, x.row.DocumentId, x.row.PageUrl }).Distinct().CountAsync(ct);
        return Ok(new { items, problems, pages, sites, pageCount });
    }
}
