namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Stores audit snapshots and retrieves them by site and UTC time range.</summary>
public interface ISnapshotRepository
{
    Task SaveAsync(AuditSnapshot snapshot, CancellationToken ct);
    Task<IReadOnlyList<AuditSnapshot>> GetRangeAsync(int siteId, DateTime fromUtc, DateTime toUtc, CancellationToken ct);
}
