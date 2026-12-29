using Microsoft.EntityFrameworkCore;

namespace Meresoft.Umbraco.SeoGeoAudit.Data;

internal sealed record ResultScope(Guid ResultId, Guid RunId, int SiteId, string Culture)
{
    public string? EditorField { get; init; }
    public int? SourceRootId { get; init; }

    /// <summary>Document profile of a page result.</summary>
    public string? Profile { get; init; }

    internal static async Task<Dictionary<Guid, ResultScope>> LoadAsync(AuditDbContext? db, Guid runId, CancellationToken ct) =>
        db is null ? [] : await db.Set<ResultScope>().AsNoTracking().Where(s => s.RunId == runId)
            .ToDictionaryAsync(s => s.ResultId, ct);
}
