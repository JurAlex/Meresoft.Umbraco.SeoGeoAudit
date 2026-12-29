namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Changes in findings between two runs.</summary>
public sealed class AuditDiff
{
    /// <summary>Baseline run identifier.</summary>
    public Guid FromRunId { get; init; }

    /// <summary>Comparison run identifier.</summary>
    public Guid ToRunId { get; init; }

    /// <summary>Number of newly detected issues.</summary>
    public int NewIssues { get; init; }

    /// <summary>Number of issues that were resolved.</summary>
    public int ResolvedIssues { get; init; }

    /// <summary>Number of issues present in both runs.</summary>
    public int PersistentIssues { get; init; }

    /// <summary>Number of changes in both runs. Entries may hold only a part of them.</summary>
    public int TotalEntries { get; init; }

    /// <summary>Indicates that a check or page was recorded in only one of the runs.</summary>
    public bool DifferentAreas { get; init; }

    /// <summary>Individual check comparisons.</summary>
    public required IReadOnlyList<DiffEntry> Entries { get; init; }
}
