namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Audit results for one document and culture.</summary>
public sealed class PageAuditResult
{
    /// <summary>Umbraco document identifier.</summary>
    public int DocumentId { get; init; }

    /// <summary>Audited page URL.</summary>
    public required string Url { get; init; }

    /// <summary>Audited culture.</summary>
    public required string Culture { get; init; }

    /// <summary>UTC time of the page audit.</summary>
    public DateTime AuditedAtUtc { get; init; }

    /// <summary>Individual check results.</summary>
    public required IReadOnlyList<AuditRunCheckResult> Results { get; init; }

    /// <summary>Health score for the page.</summary>
    public decimal HealthScore { get; init; }
}
