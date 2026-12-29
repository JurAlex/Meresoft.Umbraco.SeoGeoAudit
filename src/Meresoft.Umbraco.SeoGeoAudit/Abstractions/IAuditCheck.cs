namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Describes a single SEO or GEO check.</summary>
public interface IAuditCheck
{
    string Id { get; }
    string Title { get; }
    AuditCategory Category { get; }
    AuditSeverity Severity { get; }
    AuditApplicability AppliesTo { get; }
    string Description { get; }
    string Recommendation { get; }

    Task<CheckResult> ExecuteAsync(AuditContext ctx, CancellationToken ct);
}
