using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Meresoft.Umbraco.SeoGeoAudit.Data.Repositories;

/// <summary>Stores check results in batches and queries them by run, document or check.</summary>
public sealed class CheckResultRepository(AuditDbContext db) : ICheckResultRepository
{
    public async Task BulkInsertAsync(IEnumerable<AuditRunCheckResult> results, CancellationToken ct)
    {
        foreach (var batch in results.Chunk(500))
        {
            ct.ThrowIfCancellationRequested();
            await db.AuditRunCheckResults.AddRangeAsync(batch, ct);
            await db.SaveChangesAsync(ct);

            // Release this batch without detaching the active audit run.
            foreach (var result in batch)
                db.Entry(result).State = EntityState.Detached;
        }
    }

    public async Task<IReadOnlyList<AuditRunCheckResult>> GetByRunAsync(Guid runId, CancellationToken ct)
    {
        var rows = await db.AuditRunCheckResults.AsNoTracking()
            .Where(r => r.AuditRunId == runId)
            .OrderBy(r => r.Severity)
            .ToListAsync(ct);
        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            if (Engine.CheckScopes.Retired(r.CheckId))
                rows[i] = new AuditRunCheckResult
                {
                    Id = r.Id, AuditRunId = r.AuditRunId, CheckId = r.CheckId, Status = r.Status,
                    Severity = r.Severity, Category = r.Category, DocumentId = r.DocumentId,
                    PageUrl = r.PageUrl, DurationMs = r.DurationMs
                };
        }
        return rows;
    }

    public async Task<IReadOnlyList<AuditRunCheckResult>> GetByDocumentAsync(int documentId, CancellationToken ct) =>
        await db.AuditRunCheckResults.AsNoTracking()
            .Where(r => r.DocumentId == documentId)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<AuditRunCheckResult>> GetByCheckAsync(string checkId, int limit, CancellationToken ct) =>
        await db.AuditRunCheckResults.AsNoTracking()
            .Where(r => r.CheckId == checkId)
            .OrderByDescending(r => r.Id)
            .Take(limit)
            .ToListAsync(ct);

    public async Task<AuditRunCheckResult?> GetAsync(Guid id, CancellationToken ct) =>
        await db.AuditRunCheckResults.FindAsync([id], ct);
}
