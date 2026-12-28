using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Meresoft.Umbraco.SeoGeoAudit.Data.Repositories;

/// <summary>Persists snapshots and returns site metrics in chronological order.</summary>
public sealed class SnapshotRepository(AuditDbContext db) : ISnapshotRepository
{
    public async Task SaveAsync(AuditSnapshot snapshot, CancellationToken ct)
    {
        db.AuditSnapshots.Add(snapshot);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<AuditSnapshot>> GetRangeAsync(
        int siteId, DateTime fromUtc, DateTime toUtc, CancellationToken ct) =>
        await db.AuditSnapshots.AsNoTracking()
            .Where(s => s.SiteId == siteId && s.CapturedAtUtc >= fromUtc && s.CapturedAtUtc <= toUtc)
            .OrderBy(s => s.CapturedAtUtc)
            .ToListAsync(ct);
}
