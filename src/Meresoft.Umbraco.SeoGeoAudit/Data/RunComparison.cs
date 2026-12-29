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
        const int gone = (int)AuditStatus.NotApplicable;
        var totals = await groups.GroupBy(_ => 1).Select(g => new
        {
            Added = g.Sum(x => x.IsFailed == 1 && x.WasFailed == 0 ? 1 : 0),
            // A check that lost its subject was not fixed.
            Resolved = g.Sum(x => x.WasFailed == 1 && x.IsFailed == 0 && (x.After == null || x.After != gone) ? 1 : 0),
            Persistent = g.Sum(x => x.WasFailed == 1 && x.IsFailed == 1 ? 1 : 0),
            Single = g.Sum(x => x.Before == null || x.After == null ? 1 : 0)
        }).SingleOrDefaultAsync(ct);
        var total = totals == null ? 0 : totals.Added + totals.Resolved + totals.Persistent;
        var changes = total <= skip || take == 0 ? [] : await groups
            .Where(x => x.IsFailed == 1 || x.WasFailed == 1 && (x.After == null || x.After != gone))
            .OrderBy(x => x.CheckId).ThenBy(x => x.PageUrl).ThenBy(x => x.DocumentId).ThenBy(x => x.SiteId).ThenBy(x => x.Culture)
            .Skip(skip).Take(take).ToListAsync(ct);
        static AuditStatus Status(int failed, int? other) => failed == 1 ? AuditStatus.Failed : (AuditStatus?)other ?? AuditStatus.Skipped;
        return new AuditDiff
        {
            FromRunId = fromRun, ToRunId = toRun, NewIssues = totals?.Added ?? 0, ResolvedIssues = totals?.Resolved ?? 0,
            PersistentIssues = totals?.Persistent ?? 0, TotalEntries = total, DifferentAreas = totals?.Single > 0,
            Entries = [.. changes.Select(x => new DiffEntry
            {
                CheckId = x.CheckId,
                PageUrl = x.Culture == null ? x.PageUrl
                    : $"{x.PageUrl}#site={x.SiteId}&document={x.DocumentId}&culture={Uri.EscapeDataString(x.Culture)}",
                PreviousStatus = Status(x.WasFailed, x.Before), CurrentStatus = Status(x.IsFailed, x.After)
            })]
        };
    }
}
