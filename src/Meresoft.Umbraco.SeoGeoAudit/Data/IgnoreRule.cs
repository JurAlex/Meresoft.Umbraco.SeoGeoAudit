using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.EntityFrameworkCore;

namespace Meresoft.Umbraco.SeoGeoAudit.Data;

/// <summary>An accepted finding of one page, of one document type or of a whole site.</summary>
internal sealed class IgnoreRule
{
    internal const int MaxReason = 500;

    /// <summary>Site checks have no page, although a page audit stores them with the page that started it.</summary>
    internal static string[] Scopes(string checkId, int? documentId) =>
        CheckScopes.IsPage(checkId) && documentId != null ? ["Page", "DocumentType", "Site"] : ["Site"];

    public Guid Id { get; init; }
    public DateTime? RestoredAtUtc { get; set; }
    public int? RestoredByUserId { get; set; }
    public int RootId { get; init; }
    public required string CheckId { get; init; }
    public string? DocumentType { get; init; }
    public int? DocumentId { get; init; }
    public required string Reason { get; set; }
    public DateTime? ExpiresAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public int CreatedByUserId { get; set; }
    public required string CreatedBy { get; set; }
}

/// <summary>The rules in force when an audit starts.</summary>
internal sealed class IgnoredFindings(ILookup<(int, string), IgnoreRule> rules)
{
    internal Guid[] Ids => rules.SelectMany(group => group).Select(rule => rule.Id).Order().ToArray();

    internal static async Task<IgnoredFindings> LoadAsync(AuditDbContext db, CancellationToken ct, DateTime? startedAtUtc = null)
    {
        var now = startedAtUtc ?? DateTime.UtcNow;
        var active = await db.Set<IgnoreRule>().AsNoTracking().Where(r =>
            r.CreatedAtUtc <= now && (r.RestoredAtUtc == null || r.RestoredAtUtc > now) &&
            (r.ExpiresAtUtc == null || r.ExpiresAtUtc > now)).ToListAsync(ct);
        return new(active.ToLookup(r => (r.RootId, r.CheckId)));
    }

    /// <summary>Replaces an accepted failure. Its details stay available in the report.</summary>
    internal CheckResult Apply(CheckResult result, string checkId, int? root, string? documentType, int? documentId)
    {
        if (result.Status != AuditStatus.Failed || root is not { } site) return result;
        var page = CheckScopes.IsPage(checkId);
        var rule = rules[(site, checkId)].FirstOrDefault(r => r.DocumentId == null && r.DocumentType == null ||
            page && (r.DocumentId == null ? r.DocumentType == documentType : r.DocumentId == documentId));
        return rule == null ? result : new CheckResult
        {
            Status = AuditStatus.Ignored, DurationMs = result.DurationMs, DetailsJson = result.DetailsJson,
            Message = $"Ignored by {rule.CreatedBy}: {rule.Reason}. Finding: {result.Message}"
        };
    }
}
