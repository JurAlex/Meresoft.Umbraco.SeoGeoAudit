namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Outcomes of the same check in two runs.</summary>
public sealed class DiffEntry
{
    /// <summary>Comparison outcome, including missing baseline or current rows.</summary>
    public string Change { get; init; } = string.Empty;

    /// <summary>Registered check identifier.</summary>
    public required string CheckId { get; init; }

    /// <summary>URL of the compared page, if applicable.</summary>
    public string? PageUrl { get; init; }

    /// <summary>Outcome in the baseline run.</summary>
    public AuditStatus PreviousStatus { get; init; }

    /// <summary>Outcome in the comparison run.</summary>
    public AuditStatus CurrentStatus { get; init; }
}
