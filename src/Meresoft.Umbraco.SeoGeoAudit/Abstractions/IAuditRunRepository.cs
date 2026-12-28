namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Stores audit runs and retrieves their history by site.</summary>
public interface IAuditRunRepository
{
    Task<AuditRun> CreateAsync(AuditRun run, CancellationToken ct);
    Task UpdateAsync(AuditRun run, CancellationToken ct);
    Task<AuditRun?> GetAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<AuditRun>> GetRecentAsync(int siteId, int limit, CancellationToken ct);
}
