namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Severity of an audit finding.</summary>
public enum AuditSeverity
{
    Critical,
    Warning,
    Info,

    /// <summary>Optional advice. Reported without affecting any score.</summary>
    Recommendation
}
