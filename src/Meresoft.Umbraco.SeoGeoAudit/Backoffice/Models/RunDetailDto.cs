using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;

namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Models;

/// <summary>Run summary for history and detail views.</summary>
public sealed record RunDetailDto(Guid Id, int? SiteId, string? Culture, DateTime StartedAtUtc, DateTime? FinishedAtUtc,
    string Status, string Trigger, int TotalChecks, int PassedChecks, int FailedChecks, decimal HealthScore, string? ErrorMessage)
{
    public AuditMetrics? Metrics { get; init; }
    public Guid? ComparableRunId { get; init; }
    public int[]? PriorityCounts { get; init; }
    public int ScoreVersion => Metrics?.Version ?? 1;
    public bool HasScore => Status == "Completed" && (Metrics?.Overall.HasScore ?? TotalChecks > 0);
    public decimal Coverage => Metrics?.Overall.Coverage ?? AuditScoring.Percent(PassedChecks + FailedChecks, TotalChecks);
    public int? ErrorChecks => Metrics?.Overall.Errors;
    public int? SkippedChecks => Metrics?.Overall.Skipped;
    public bool Truncated => ErrorMessage?.StartsWith("Truncated:", StringComparison.Ordinal) == true;

    internal static RunDetailDto From(AuditRun run, AuditMetrics? metrics) => new(run.Id, run.SiteId, run.Culture, run.StartedAtUtc,
        run.FinishedAtUtc, run.Status.ToString(), run.Trigger.ToString(), run.TotalChecks, run.PassedChecks,
        run.FailedChecks, run.HealthScore, run.ErrorMessage) {
            Metrics = metrics, PriorityCounts = metrics == null ? null : Counts(metrics)
        };

    internal static int[] Counts(AuditMetrics metrics) =>
        [metrics.CriticalCount, metrics.WarningCount, metrics.InfoCount, metrics.Overall.Errors, metrics.RecommendationCount];
}
