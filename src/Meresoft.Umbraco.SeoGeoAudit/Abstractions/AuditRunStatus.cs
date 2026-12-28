namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Execution state of an audit run.</summary>
public enum AuditRunStatus
{
    Running,
    Completed,
    Failed,
    Cancelled
}
