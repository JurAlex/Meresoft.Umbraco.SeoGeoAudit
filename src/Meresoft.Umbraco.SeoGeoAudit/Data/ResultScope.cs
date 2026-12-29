using Microsoft.EntityFrameworkCore;

namespace Meresoft.Umbraco.SeoGeoAudit.Data;

internal sealed record ResultScope(Guid ResultId, Guid RunId, int SiteId, string Culture)
{
    public string? EditorField { get; init; }
    public int? SourceRootId { get; init; }

    /// <summary>Document profile of a page result.</summary>
    public string? Profile { get; init; }

    /// <summary>Document type alias of a page result.</summary>
    public string? DocumentType { get; init; }

    /// <summary>Template that rendered the page at the time of the audit.</summary>
    public int? TemplateId { get; init; }

    internal static async Task<Dictionary<Guid, ResultScope>> LoadAsync(AuditDbContext? db, Guid runId, CancellationToken ct) =>
        db is null ? [] : await db.Set<ResultScope>().AsNoTracking().Where(s => s.RunId == runId)
            .ToDictionaryAsync(s => s.ResultId, ct);
}
