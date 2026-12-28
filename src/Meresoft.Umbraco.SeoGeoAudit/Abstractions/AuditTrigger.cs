namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Source of an audit run request.</summary>
public enum AuditTrigger
{
    Manual,
    Scheduled,
    Api
}
