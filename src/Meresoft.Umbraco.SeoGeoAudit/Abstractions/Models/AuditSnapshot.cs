namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Site health metrics captured at a point in time.</summary>
public sealed class AuditSnapshot
{
    /// <summary>Snapshot identifier.</summary>
    public Guid Id { get; init; }

    /// <summary>Audited site identifier.</summary>
    public int SiteId { get; init; }

    /// <summary>UTC time of capture.</summary>
    public DateTime CapturedAtUtc { get; init; }

    /// <summary>Overall site health score.</summary>
    public decimal HealthScore { get; init; }

    /// <summary>Health scores by category in JSON format.</summary>
    public required string CategoryScoresJson { get; init; }

    /// <summary>Total number of checks.</summary>
    public int TotalChecks { get; init; }

    /// <summary>Number of checks that failed.</summary>
    public int FailedChecks { get; init; }

    /// <summary>Number of critical findings.</summary>
    public int CriticalCount { get; init; }

    /// <summary>Number of warnings.</summary>
    public int WarningCount { get; init; }

    /// <summary>Number of informational findings.</summary>
    public int InfoCount { get; init; }
}
