namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Execution state and summary of an audit.</summary>
public sealed class AuditRun
{
    /// <summary>Run identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>UTC time when the run started.</summary>
    public DateTime StartedAtUtc { get; set; }

    /// <summary>UTC completion time, if the run has finished.</summary>
    public DateTime? FinishedAtUtc { get; set; }

    /// <summary>Current execution state.</summary>
    public AuditRunStatus Status { get; set; }

    /// <summary>Source of the run request.</summary>
    public AuditTrigger Trigger { get; set; }

    /// <summary>Site selected for the run, if specified.</summary>
    public int? SiteId { get; set; }

    /// <summary>Culture selected for the run, if specified.</summary>
    public string? Culture { get; set; }

    /// <summary>Total number of checks.</summary>
    public int TotalChecks { get; set; }

    /// <summary>Number of checks that passed.</summary>
    public int PassedChecks { get; set; }

    /// <summary>Number of checks that failed.</summary>
    public int FailedChecks { get; set; }

    /// <summary>Overall health score.</summary>
    public decimal HealthScore { get; set; }

    /// <summary>Diagnostic message for a failed run.</summary>
    public string? ErrorMessage { get; set; }
}
