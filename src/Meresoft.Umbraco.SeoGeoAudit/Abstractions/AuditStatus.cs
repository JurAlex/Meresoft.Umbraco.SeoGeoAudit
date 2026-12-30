namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Outcome of a check.</summary>
public enum AuditStatus
{
    Passed,
    Failed,
    Skipped,
    Error,

    /// <summary>The check has no subject here. Excluded from scores, coverage and totals.</summary>
    NotApplicable,

    /// <summary>A failure excluded by a rule active when the run started. Evidence is retained.</summary>
    Ignored
}
