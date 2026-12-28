using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using System.Text.Json;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

/// <summary>Health and coverage of one set of results.</summary>
public sealed record Score(decimal HealthScore, bool HasScore, decimal Coverage, int Passed, int Failed, int Skipped, int Errors);

/// <summary>Versioned metrics captured when the audit finishes.</summary>
public sealed record AuditMetrics(int Version, Score Overall, Score? Seo, Score? Geo,
    IReadOnlyDictionary<string, Score> Categories, int CriticalCount, int WarningCount, int InfoCount)
{
    internal AuditSnapshot Snapshot(int siteId, DateTime capturedAtUtc) => new()
    {
        Id = Guid.NewGuid(), SiteId = siteId, CapturedAtUtc = capturedAtUtc,
        HealthScore = Overall.HealthScore, CategoryScoresJson = JsonSerializer.Serialize(Categories),
        TotalChecks = Overall.Passed + Overall.Failed + Overall.Skipped + Overall.Errors,
        FailedChecks = Overall.Failed, CriticalCount = CriticalCount, WarningCount = WarningCount, InfoCount = InfoCount
    };
}

// One accumulator per run. Merge each completed batch on the writer thread.
internal sealed class AuditScoring(IAuditCheckRegistry registry)
{
    private sealed class Counter
    {
        private int passed, failed, skipped, errors;
        private long earned, possible;

        internal void Add(AuditRunCheckResult row, int count)
        {
            var weight = row.Severity switch
            {
                AuditSeverity.Critical => 10, AuditSeverity.Warning => 3, AuditSeverity.Info => 1,
                _ => throw new ArgumentOutOfRangeException(nameof(row.Severity))
            };
            switch (row.Status)
            {
                case AuditStatus.Passed: passed += count; earned += weight * (long)count; possible += weight * (long)count; break;
                case AuditStatus.Failed: failed += count; possible += weight * (long)count; break;
                case AuditStatus.Skipped: skipped += count; break;
                case AuditStatus.Error: errors += count; break;
                default: throw new ArgumentOutOfRangeException(nameof(row.Status));
            }
        }

        internal Score Finish() => new(Percent(earned, possible), possible > 0,
            Percent(passed + failed, passed + failed + skipped + errors), passed, failed, skipped, errors);
    }

    private readonly Counter overall = new(), seo = new(), geo = new();
    private readonly Dictionary<AuditCategory, Counter> categories = Enum.GetValues<AuditCategory>()
        .ToDictionary(category => category, _ => new Counter());
    private readonly Dictionary<AuditSeverity, int> failures = [];

    internal static decimal Percent(long part, long total) =>
        total == 0 ? 0 : Math.Round(100m * part / total, 2, MidpointRounding.ToEven);

    internal void Add(IEnumerable<AuditRunCheckResult> rows)
    {
        foreach (var row in rows) Add(row, 1);
    }

    internal void Add(AuditRunCheckResult row, int count)
    {
        overall.Add(row, count);
        categories[row.Category].Add(row, count);
        var topic = registry.GetById(row.CheckId)?.AppliesTo;
        if (topic is AuditApplicability.Seo or AuditApplicability.Both) seo.Add(row, count);
        if (topic is AuditApplicability.Geo or AuditApplicability.Both) geo.Add(row, count);
        if (row.Status == AuditStatus.Failed)
            failures[row.Severity] = failures.GetValueOrDefault(row.Severity) + count;
    }

    internal AuditMetrics Finish() => new(2, overall.Finish(), seo.Finish(), geo.Finish(),
        categories.ToDictionary(pair => pair.Key.ToString(), pair => pair.Value.Finish()),
        failures.GetValueOrDefault(AuditSeverity.Critical), failures.GetValueOrDefault(AuditSeverity.Warning),
        failures.GetValueOrDefault(AuditSeverity.Info));
}
