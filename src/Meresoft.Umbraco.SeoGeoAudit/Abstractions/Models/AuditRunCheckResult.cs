namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Recorded outcome of one check in an audit run.</summary>
public sealed class AuditRunCheckResult
{
    /// <summary>Result identifier.</summary>
    public Guid Id { get; init; }

    /// <summary>Identifier of the owning audit run.</summary>
    public Guid AuditRunId { get; init; }

    /// <summary>Registered check identifier.</summary>
    public required string CheckId { get; init; }

    /// <summary>Area evaluated by the check.</summary>
    public AuditCategory Category { get; init; }

    /// <summary>Severity assigned to the finding.</summary>
    public AuditSeverity Severity { get; init; }

    /// <summary>Outcome of the check.</summary>
    public AuditStatus Status { get; init; }

    /// <summary>Optional diagnostic message.</summary>
    public string? Message { get; init; }

    /// <summary>URL evaluated by a page check.</summary>
    public string? PageUrl { get; init; }

    /// <summary>Umbraco document identifier, if applicable.</summary>
    public int? DocumentId { get; init; }

    /// <summary>Additional diagnostic data in JSON format.</summary>
    public string? DetailsJson { get; init; }

    /// <summary>Execution time in milliseconds.</summary>
    public long DurationMs { get; init; }
}
