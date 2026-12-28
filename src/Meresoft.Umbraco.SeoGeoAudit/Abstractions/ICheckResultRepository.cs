namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Stores check results and retrieves them by run, document or check.</summary>
public interface ICheckResultRepository
{
    Task BulkInsertAsync(IEnumerable<AuditRunCheckResult> results, CancellationToken ct);
    Task<IReadOnlyList<AuditRunCheckResult>> GetByRunAsync(Guid runId, CancellationToken ct);
    Task<IReadOnlyList<AuditRunCheckResult>> GetByDocumentAsync(int documentId, CancellationToken ct);
    Task<IReadOnlyList<AuditRunCheckResult>> GetByCheckAsync(string checkId, int limit, CancellationToken ct);
    Task<AuditRunCheckResult?> GetAsync(Guid id, CancellationToken ct);
}
