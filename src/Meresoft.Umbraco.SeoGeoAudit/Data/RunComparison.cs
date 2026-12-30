using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Meresoft.Umbraco.SeoGeoAudit.Data;

/// <summary>Compares two runs in the database. Only the requested changes are loaded.</summary>
internal static class RunComparison
{
    internal static async Task<AuditDiff> LoadAsync(AuditDbContext db, Guid fromRun, Guid toRun, int skip, int take, CancellationToken ct)
    {
        // One group is one check of one page in both runs. A failure outweighs other outcomes of the same check.
        var groups = from r in db.AuditRunCheckResults.AsNoTracking()
                     where r.AuditRunId == fromRun || r.AuditRunId == toRun
                     join s in db.Set<ResultScope>() on r.Id equals s.ResultId into scopes
                     from s in scopes.DefaultIfEmpty()
                     group r by new { r.CheckId, r.PageUrl, r.DocumentId, SiteId = (int?)s!.SiteId, s.Culture } into g
                     select new
                     {
                         g.Key.CheckId, g.Key.PageUrl, g.Key.DocumentId, g.Key.SiteId, g.Key.Culture,
                         WasFailed = g.Max(r => r.AuditRunId == fromRun && r.Status == AuditStatus.Failed ? 1 : 0),
                         IsFailed = g.Max(r => r.AuditRunId == toRun && r.Status == AuditStatus.Failed ? 1 : 0),
                         Before = g.Min(r => r.AuditRunId == fromRun ? (int?)r.Status : null),
                         After = g.Min(r => r.AuditRunId == toRun ? (int?)r.Status : null)
                     };
        const int passed = (int)AuditStatus.Passed;
        const int gone = (int)AuditStatus.NotApplicable;
        var totals = await groups.GroupBy(_ => 1).Select(g => new
        {
            Added = g.Sum(x => x.IsFailed == 1 && x.WasFailed == 0 && x.Before == passed ? 1 : 0),
            WithoutBaseline = g.Sum(x => x.IsFailed == 1 && x.WasFailed == 0 && (x.Before == null || x.Before != passed) ? 1 : 0),
            Resolved = g.Sum(x => x.WasFailed == 1 && x.IsFailed == 0 && x.After == passed ? 1 : 0),
            Unverified = g.Sum(x => x.WasFailed == 1 && x.IsFailed == 0 &&
                (x.After == (int)AuditStatus.Error || x.After == (int)AuditStatus.Skipped || x.After == (int)AuditStatus.Ignored) ? 1 : 0),
            OutOfScope = g.Sum(x => x.WasFailed == 1 && x.After == null ? 1 : 0),
            NotApplicable = g.Sum(x => x.WasFailed == 1 && x.IsFailed == 0 && x.After == gone ? 1 : 0),
            Persistent = g.Sum(x => x.WasFailed == 1 && x.IsFailed == 1 ? 1 : 0),
            Single = g.Sum(x => x.Before == null || x.After == null ? 1 : 0)
        }).SingleOrDefaultAsync(ct);
        var total = totals == null ? 0 : totals.Added + totals.Resolved + totals.Persistent
            + totals.WithoutBaseline + totals.Unverified + totals.OutOfScope + totals.NotApplicable;
        var changes = total <= skip || take == 0 ? [] : await groups
            .Where(x => x.IsFailed == 1 || x.WasFailed == 1)
            .OrderBy(x => x.CheckId).ThenBy(x => x.PageUrl).ThenBy(x => x.DocumentId).ThenBy(x => x.SiteId).ThenBy(x => x.Culture)
            .Skip(skip).Take(take).ToListAsync(ct);
        static AuditStatus Status(int failed, int? other) => failed == 1 ? AuditStatus.Failed : (AuditStatus?)other ?? AuditStatus.Skipped;
        var metrics = await RunMetrics.LoadAsync(db, [fromRun, toRun], ct);
        var previous = metrics.GetValueOrDefault(fromRun);
        var current = metrics.GetValueOrDefault(toRun);
        return new AuditDiff
        {
            ConfigurationWarning = Engine.AuditConfiguration.Warning(previous, current),
            FromScoreVersion = previous?.Version ?? 1, ToScoreVersion = current?.Version ?? 1,
            FromRunId = fromRun, ToRunId = toRun, NewIssues = totals?.Added ?? 0, ResolvedIssues = totals?.Resolved ?? 0,
            Unverified = totals?.Unverified ?? 0,
            OutOfScope = totals?.OutOfScope ?? 0,
            NotApplicable = totals?.NotApplicable ?? 0,
            WithoutBaseline = totals?.WithoutBaseline ?? 0,
            PersistentIssues = totals?.Persistent ?? 0, TotalEntries = total, DifferentAreas = totals?.Single > 0,
            Entries = [.. changes.Select(x => new DiffEntry
            {
                CheckId = x.CheckId,
                Change = x.IsFailed == 1
                    ? x.WasFailed == 1 ? "Persistent" : x.Before == passed ? "Regression" : "WithoutBaseline"
                    : x.After switch { passed => "Resolved", gone => "NotApplicable", null => "OutOfScope", _ => "Unverified" },
                PageUrl = x.Culture == null ? x.PageUrl
                    : $"{x.PageUrl}#site={x.SiteId}&document={x.DocumentId}&culture={Uri.EscapeDataString(x.Culture)}",
                PreviousStatus = Status(x.WasFailed, x.Before), CurrentStatus = Status(x.IsFailed, x.After)
            })]
        };
    }
}
