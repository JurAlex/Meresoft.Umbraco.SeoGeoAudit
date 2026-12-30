using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.EntityFrameworkCore;

namespace Meresoft.Umbraco.SeoGeoAudit.Data;

internal static class RunMetrics
{
    internal const string Column = "ScoreMetricsJson";

    internal static void MarkScope(AuditDbContext? db, AuditRun run, bool site)
    {
        if (db != null) db.Entry(run).Property<bool?>("IsSiteAudit").CurrentValue = site;
    }

    internal static IQueryable<AuditRun> SiteAudits(this IQueryable<AuditRun> runs) =>
        runs.Where(r => EF.Property<bool?>(r, "IsSiteAudit") == true);

    internal static void Apply(AuditDbContext? db, AuditRun run, AuditMetrics metrics, AuditProgress? progress = null)
    {
        var score = metrics.Overall;
        run.PassedChecks = score.Passed;
        run.FailedChecks = score.Failed;
        run.TotalChecks = score.Passed + score.Failed + score.Skipped + score.Errors;
        run.HealthScore = score.HealthScore;
        if (db != null && progress != null)
        {
            db.Entry(run).Property<int?>("OwnerUserId").CurrentValue = progress.Owner;
            db.Entry(run).Property<int?>("PlannedPages").CurrentValue = progress.Planned;
            db.Entry(run).Property<int?>("ProcessedPages").CurrentValue = progress.Processed;
        }
        if (db != null)
            db.Entry(run).Property<string?>(Column).CurrentValue = JsonSerializer.Serialize(metrics);
    }

    internal static async Task<Dictionary<Guid, AuditMetrics>> LoadAsync(AuditDbContext db, Guid[] ids, CancellationToken ct)
    {
        var records = await db.AuditRuns.Where(r => ids.Contains(r.Id))
            .Select(r => new { r.Id, Json = EF.Property<string?>(r, Column) }).ToListAsync(ct);
        return records.Where(r => r.Json != null).ToDictionary(r => r.Id, r => JsonSerializer.Deserialize<AuditMetrics>(r.Json!)!);
    }

    internal static async Task<AuditMetrics?> GetAsync(AuditDbContext? db, Guid id, CancellationToken ct) =>
        db == null ? null : (await LoadAsync(db, [id], ct)).GetValueOrDefault(id);
}
