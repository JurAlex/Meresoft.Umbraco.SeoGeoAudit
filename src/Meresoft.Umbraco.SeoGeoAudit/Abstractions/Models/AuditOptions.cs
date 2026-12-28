namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Scope and execution overrides for an audit run.</summary>
public sealed class AuditOptions
{
    /// <summary>Origin of the audit request.</summary>
    public AuditTrigger Trigger { get; init; } = AuditTrigger.Manual;

    /// <summary>Optional site identifier.</summary>
    public int? SiteId { get; init; }

    /// <summary>Optional culture filter.</summary>
    public string? Culture { get; init; }

    /// <summary>Whether to include performance checks.</summary>
    public bool IncludePerformance { get; init; }

    /// <summary>Whether to include GEO checks.</summary>
    public bool IncludeGeo { get; init; }

    /// <summary>Whether to request a full audit.</summary>
    public bool Full { get; init; }

    /// <summary>Optional list of check identifiers to run.</summary>
    public string[]? OnlyChecks { get; init; }

    /// <summary>Maximum parallelism, or <c>null</c> to use SeoGeoAuditOptions.Engine.MaxDegreeOfParallelism.</summary>
    public int? MaxDegreeOfParallelism { get; init; }

    /// <summary>Timeout per check, or <c>null</c> to use SeoGeoAuditOptions.Engine.CheckTimeoutMinutes.</summary>
    public int? CheckTimeoutMinutes { get; init; }
}
