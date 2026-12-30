using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

/// <summary>Health and coverage of one set of results.</summary>
public sealed record Score(decimal HealthScore, bool HasScore, decimal Coverage, int Passed, int Failed, int Skipped, int Errors)
{
    /// <summary>Checks without a subject. Not part of coverage or totals.</summary>
    public int NotApplicable { get; init; }

    /// <summary>Original failures excluded from this score by an explicit decision.</summary>
    public int Ignored { get; init; }
}

/// <summary>Why a whole site is closed to search engines.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BlockerReason>))]
public enum BlockerReason
{
    /// <summary>No requested page returned a successful response.</summary>
    Unavailable,

    /// <summary>robots.txt closes every domain of the site to all crawlers.</summary>
    RobotsDisallowAll,

    /// <summary>Every page that could be read has noindex.</summary>
    NoindexEverywhere
}

/// <summary>A reason that limits the score of one site.</summary>
public sealed record ScoreBlocker(int SiteId, BlockerReason Reason)
{
    /// <summary>Highest score of a closed site in percent.</summary>
    public const decimal MaxScore = 30;

    /// <summary>Cap applied when the audit finished.</summary>
    public decimal Cap { get; init; } = MaxScore;

    /// <summary>Incomplete evidence can trigger a warning but never a score cap.</summary>
    public bool Possible { get; init; }

    /// <summary>Why the evidence could not establish a site-wide condition.</summary>
    public string? EvidenceGap { get; init; }

    internal string Text => Reason switch
    {
        BlockerReason.Unavailable => "The site is unavailable",
        BlockerReason.RobotsDisallowAll => "robots.txt blocks the whole site",
        BlockerReason.NoindexEverywhere => "Every audited page has noindex",
        _ => Reason.ToString()
    };
}

/// <summary>Versioned metrics captured when the audit finishes.</summary>
public sealed record AuditMetrics(int Version, Score Overall, Score? Seo, Score? Geo,
    IReadOnlyDictionary<string, Score> Categories, int CriticalCount, int WarningCount, int InfoCount)
{
    /// <summary>Zero-weight GEO findings, unavailable in earlier runs.</summary>
    public int? GeoRecommendations { get; init; }

    /// <summary>Quick or Complete for document audits, absent in site and historical reports.</summary>
    public string? PageMode { get; init; }

    /// <summary>Versioned digest of the effective audit settings, absent in older reports.</summary>
    public string? ConfigurationFingerprint { get; init; }

    /// <summary>Failed optional advice. It carries no weight.</summary>
    public int RecommendationCount { get; init; }

    /// <summary>Sites of this run that are closed to search engines.</summary>
    public IReadOnlyList<ScoreBlocker> Blockers { get; init; } = [];

    /// <summary>Whether the blockers limit these scores. False while at least one audited site is open.</summary>
    public bool Capped { get; init; }

    internal AuditSnapshot Snapshot(int siteId, DateTime capturedAtUtc) => new()
    {
        Id = Guid.NewGuid(), SiteId = siteId, CapturedAtUtc = capturedAtUtc,
        HealthScore = Overall.HealthScore, CategoryScoresJson = JsonSerializer.Serialize(Categories),
        TotalChecks = Overall.Passed + Overall.Failed + Overall.Skipped + Overall.Errors,
        FailedChecks = Overall.Failed, CriticalCount = CriticalCount, WarningCount = WarningCount, InfoCount = InfoCount
    };
}

// One accumulator per run. Merge each completed batch on the writer thread.
// Weights and applicability live in the rows, so stored rows of an older version keep their original score.
internal sealed class AuditScoring(IAuditCheckRegistry registry, int version = AuditScoring.CurrentVersion)
{
    internal string? PageMode { get; init; }
    internal string? ConfigurationFingerprint { get; set; }
    internal const int CurrentVersion = 4;

    internal static int Weight(AuditSeverity severity) => severity switch
        {
            AuditSeverity.Critical => 10, AuditSeverity.Warning => 3, AuditSeverity.Info => 1,
            AuditSeverity.Recommendation => 0,
            _ => throw new ArgumentOutOfRangeException(nameof(severity))
        };

    private sealed class Counter
    {
        private int passed, failed, skipped, errors, notApplicable, ignored;
        private long earned, possible;

        internal void Add(AuditRunCheckResult row, int count)
        {
            var weight = Weight(row.Severity);
            switch (row.Status)
            {
                case AuditStatus.Passed: passed += count; earned += weight * (long)count; possible += weight * (long)count; break;
                case AuditStatus.Failed: failed += count; possible += weight * (long)count; break;
                case AuditStatus.Skipped: skipped += count; break;
                case AuditStatus.Error: errors += count; break;
                case AuditStatus.Ignored: ignored += count; break;
                case AuditStatus.NotApplicable: notApplicable += count; break;
                default: throw new ArgumentOutOfRangeException(nameof(row.Status));
            }
        }

        internal Score Finish(decimal cap) => new(Math.Min(cap, Percent(earned, possible)), possible > 0,
            Percent(passed + failed, passed + failed + skipped + errors), passed, failed, skipped, errors)
            { NotApplicable = notApplicable, Ignored = ignored };
    }

    private int geoRecommendations;
    private readonly Counter overall = new(), seo = new(), geo = new();
    private readonly Dictionary<AuditCategory, Counter> categories = Enum.GetValues<AuditCategory>()
        .ToDictionary(category => category, _ => new Counter());
    private readonly Dictionary<AuditSeverity, int> failures = [];
    private IReadOnlyList<ScoreBlocker> blockers = [];
    private bool capped;

    // The caller decides whether the listed sites cover everything that was scored here.
    internal void Limit(IReadOnlyList<ScoreBlocker> reasons, bool apply)
    {
        blockers = reasons;
        capped = apply && reasons.Any(b => !b.Possible);
    }

    internal static decimal Percent(long part, long total) =>
        total == 0 ? 0 : Math.Round(100m * part / total, 2, MidpointRounding.ToEven);

    internal void Add(IEnumerable<AuditRunCheckResult> rows)
    {
        foreach (var row in rows) Add(row, 1);
    }

    internal void Add(AuditRunCheckResult row, int count)
    {
        if (row.Category == AuditCategory.Geo && row.Status == AuditStatus.Failed && row.Severity == AuditSeverity.Recommendation)
            geoRecommendations += count;
        overall.Add(row, count);
        categories[row.Category].Add(row, count);
        var topic = registry.GetById(row.CheckId)?.AppliesTo
            ?? (CheckScopes.Withdrawn(row.CheckId) ? AuditApplicability.Geo : null);
        if (topic is AuditApplicability.Seo or AuditApplicability.Both) seo.Add(row, count);
        if (topic is AuditApplicability.Geo or AuditApplicability.Both) geo.Add(row, count);
        if (row.Status == AuditStatus.Failed)
            failures[row.Severity] = failures.GetValueOrDefault(row.Severity) + count;
    }

    internal AuditMetrics Finish()
    {
        var cap = capped ? blockers.Where(b => !b.Possible).Min(b => b.Cap) : 100;
        return new AuditMetrics(version, overall.Finish(cap), seo.Finish(cap), geo.Finish(cap),
            categories.ToDictionary(pair => pair.Key.ToString(), pair => pair.Value.Finish(100)),
            failures.GetValueOrDefault(AuditSeverity.Critical), failures.GetValueOrDefault(AuditSeverity.Warning),
            failures.GetValueOrDefault(AuditSeverity.Info))
        {
            GeoRecommendations = geoRecommendations,
            PageMode = PageMode,
            ConfigurationFingerprint = ConfigurationFingerprint,
            RecommendationCount = failures.GetValueOrDefault(AuditSeverity.Recommendation),
            Blockers = blockers, Capped = capped
        };
    }
}
