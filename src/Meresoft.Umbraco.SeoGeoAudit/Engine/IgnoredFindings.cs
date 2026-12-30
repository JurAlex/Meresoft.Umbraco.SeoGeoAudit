using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.EntityFrameworkCore;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

internal sealed record IgnoreRule(Guid Id, int SiteId, string CheckId, string Scope, int? DocumentId,
    string? DocumentType, string Reason, int Author, DateTime CreatedUtc, DateTime? UntilUtc,
    int? RestoredBy = null, DateTime? RestoredUtc = null)
{
    internal const string Prefix = "Ignore.";
    internal bool Active(DateTime at) => CreatedUtc <= at && (UntilUtc == null || at < UntilUtc) &&
        (RestoredUtc == null || at < RestoredUtc);

    internal static IgnoreRule? Read(AuditSetting row)
    {
        try
        {
            var rule = JsonSerializer.Deserialize<IgnoreRule>(row.ValueJson);
            return rule != null && rule.SiteId == row.SiteId && rule.Id == row.Id ? rule : null;
        }
        catch (JsonException) { return null; }
    }
}

internal sealed class IgnoredFindings
{
    private readonly Dictionary<(int Site, string Check), List<IgnoreRule>> rules = [];
    internal Guid[] Ids => rules.Values.SelectMany(g => g).Select(r => r.Id).Order().ToArray();

    internal static async Task<IgnoredFindings> SnapshotAsync(AuditDbContext? db, AuditRun run, CancellationToken ct)
    {
        var snapshot = new IgnoredFindings();
        if (db == null) return snapshot;
        var entries = db.AuditSettings.AsNoTracking().Where(r => r.Key.StartsWith(IgnoreRule.Prefix) &&
            (run.SiteId == null || r.SiteId == run.SiteId));
        await foreach (var row in entries.AsAsyncEnumerable().WithCancellation(ct))
        {
            if (IgnoreRule.Read(row) is not { } rule || !rule.Active(run.StartedAtUtc)) continue;
            var key = (rule.SiteId, rule.CheckId);
            if (!snapshot.rules.TryGetValue(key, out var group)) snapshot.rules[key] = group = [];
            group.Add(rule);
        }
        return snapshot;
    }

    internal AuditStatus Apply(AuditStatus status, string check, int? site, int? document, string? type)
    {
        if (status != AuditStatus.Failed || site == null || !rules.TryGetValue((site.Value, check), out var group))
            return status;
        return group.Any(r => r.Scope switch
        {
            "site" => true,
            "page" => document != null && r.DocumentId == document,
            "documentType" => type != null && string.Equals(r.DocumentType, type, StringComparison.OrdinalIgnoreCase),
            _ => false
        }) ? AuditStatus.Ignored : status;
    }
}
