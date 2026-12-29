namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Runs, retrieves, compares and exports SEO and GEO audits.</summary>
public interface ISeoGeoAuditService
{
    Task<AuditRun> RunAsync(AuditOptions options, CancellationToken ct = default);
    Task<AuditRun?> GetRunAsync(Guid runId, CancellationToken ct = default);
    Task<IReadOnlyList<AuditRun>> GetRecentRunsAsync(int siteId, int limit = 20, CancellationToken ct = default);
    Task<AuditDiff> DiffAsync(Guid fromRunId, Guid toRunId, CancellationToken ct = default);
    Task<PageAuditResult> AuditPageAsync(int documentId, string culture, CancellationToken ct = default);
    Task<AutoFixResult> ApplyFixAsync(Guid checkResultId, int userId, CancellationToken ct = default);

    /// <summary>Writes the report to the destination in parts. An unknown run throws before anything is written.</summary>
    Task ExportAsync(Guid runId, ExportFormat format, Stream destination, CancellationToken ct = default);
}
