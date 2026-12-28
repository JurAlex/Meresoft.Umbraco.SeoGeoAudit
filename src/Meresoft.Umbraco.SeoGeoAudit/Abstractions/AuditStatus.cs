namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Outcome of a check.</summary>
public enum AuditStatus
{
    Passed,
    Failed,
    Skipped,
    Error
}
