using System.Security.Cryptography;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

internal static class AuditConfiguration
{
    internal static string Capture(IEnumerable<IAuditCheck> checks, ProfileSet profiles,
        IReadOnlyDictionary<string, string> thresholds, SeoGeoAuditOptions options, string? pageType = null, Guid[]? ignored = null)
    {
        static string[] Names(IEnumerable<string> names) =>
            names.Select(n => n.ToLowerInvariant()).Distinct().Order(StringComparer.Ordinal).ToArray();
        var ordered = checks.OrderBy(c => c.Id, StringComparer.Ordinal).ToArray();
        var rules = ordered.Select(c => new
        {
            c.Id, c.Category, c.AppliesTo, c.Severity, Weight = AuditScoring.Weight(c.Severity)
        }).ToArray();
        var assignments = pageType == null ? Names(profiles.MappedTypes.Prepend("")) : Names([pageType]);
        var effective = assignments.Select(alias =>
        {
            var profile = profiles.For(alias);
            return new
            {
                alias, Name = profile.Name.ToLowerInvariant(),
                Weights = ordered.Select(c => new { Severity = profile.Severity(c), Weight = AuditScoring.Weight(profile.Severity(c)) }),
                Excluded = rules.Where(r => profile.Exclude.Contains(r.Id)).Select(r => r.Id),
                Limits = profile.Limits(thresholds).Select(p => new { Key = p.Key.ToLowerInvariant(), p.Value })
                    .OrderBy(p => p.Key, StringComparer.Ordinal)
            };
        });
        var scope = options.Scope;
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            options.Engine.MaxLinksPerPage, options.Engine.MaxImagesPerPage, options.Engine.MaxLinkTargetsPerRun, options.Engine.MaxLinkRedirects,
            rules, effective, ignored, Page = pageType != null,
            Scope = pageType == null ? new
            {
                Paths = Names(scope.ExcludePaths), Types = Names(scope.ExcludeDocumentTypes),
                scope.IncludeDrafts, options.Engine.MaxPagesPerRun
            } : null
        });
        return "v1-" + Convert.ToHexString(SHA256.HashData(bytes));
    }

    internal static bool Known(AuditMetrics? metrics) =>
        metrics is { Version: AuditScoring.CurrentVersion, ConfigurationFingerprint: { Length: 67 } value }
        && value.StartsWith("v1-", StringComparison.Ordinal) && value.AsSpan(3).IndexOfAnyExcept("0123456789ABCDEF") < 0;

    internal static string? Warning(AuditMetrics? from, AuditMetrics? to) =>
        !Known(from) || !Known(to) ? "Unknown" :
        from!.ConfigurationFingerprint != to!.ConfigurationFingerprint ? "Different" : null;

    internal static string ExportNote(AuditMetrics? metrics) => Known(metrics)
        ? "Compare only reports with matching configurations and score versions."
        : "Unknown audit configuration or score version. Scores may not be comparable.";
}
