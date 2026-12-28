using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

/// <summary>Prunes expired records while preserving active runs and the retention period for legacy logs.</summary>
public sealed class AuditRetentionService(AuditDbContext db, IOptions<SeoGeoAuditOptions> options, TimeProvider clock)
{
    internal const int BatchSize = 500;

    public async Task CleanAsync(CancellationToken ct)
    {
        var storage = options.Value.Storage;
        var now = clock.GetUtcNow().UtcDateTime;
        var cutoff = now.AddMonths(-storage.RetentionMonths);
        var rollback = now.AddDays(-storage.FixRollbackDays);
        var active = db.AuditRuns.Where(r => r.Status == AuditRunStatus.Running).Select(r => r.Id);
        var protectedRuns = from log in db.AuditFixLogs
                            join row in db.AuditRunCheckResults on log.CheckResultId equals row.Id
                            where storage.FixRollbackDays > 0 && !log.IsRolledBack && log.AppliedAtUtc > rollback
                            select row.AuditRunId;
        var expired = db.AuditRuns.Where(r => r.Status != AuditRunStatus.Running &&
            (r.FinishedAtUtc ?? r.StartedAtUtc) < cutoff && !protectedRuns.Contains(r.Id));
        var activeResults = db.AuditRunCheckResults.Where(r => active.Contains(r.AuditRunId)).Select(r => r.Id);
        await DeleteAsync(db.AuditFixLogs.Where(l => (l.RolledBackAtUtc ?? l.AppliedAtUtc) < cutoff &&
            (l.IsRolledBack || storage.FixRollbackDays == 0 || l.AppliedAtUtc <= rollback) &&
            !activeResults.Contains(l.CheckResultId)).OrderBy(l => l.Id), ct);
        await DeleteAsync(db.AuditSnapshots.Where(s => s.CapturedAtUtc < cutoff &&
            !active.Any(id => id == EF.Property<Guid?>(s, "RunId"))).OrderBy(s => s.Id), ct);
        await DeleteAsync(db.AuditRunCheckResults.Where(row => expired.Any(r => r.Id == row.AuditRunId))
            .OrderBy(row => row.Id), ct);
        await DeleteAsync(expired.Where(r => !db.AuditRunCheckResults.Any(row => row.AuditRunId == r.Id))
            .OrderBy(r => r.Id), ct);
    }

    private static async Task DeleteAsync<T>(IQueryable<T> rows, CancellationToken ct) where T : class
    {
        while (await rows.Take(BatchSize).ExecuteDeleteAsync(ct) == BatchSize)
            ct.ThrowIfCancellationRequested();
    }
}
