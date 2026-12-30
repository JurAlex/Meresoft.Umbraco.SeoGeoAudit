namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Changes in findings between two runs.</summary>
public sealed class AuditDiff
{
    internal int FromScoreVersion { get; init; }
    internal int ToScoreVersion { get; init; }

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

    /// <summary>Failed checks followed by an error or skip.</summary>
    public int Unverified { get; init; }

    /// <summary>Failures absent from the later run.</summary>
    public int OutOfScope { get; init; }

    /// <summary>Unknown or Different when the saved settings cannot be compared.</summary>
    public string? ConfigurationWarning { get; init; }

    /// <summary>Failures whose subject no longer applies.</summary>
    public int NotApplicable { get; init; }

    /// <summary>First observations without a comparable baseline.</summary>
    public int WithoutBaseline { get; init; }

    /// <summary>Number of changes in both runs. Entries may hold only a part of them.</summary>
    public int TotalEntries { get; init; }

    /// <summary>Indicates that a check or page was recorded in only one of the runs.</summary>
    public bool DifferentAreas { get; init; }

    /// <summary>Individual check comparisons.</summary>
    public required IReadOnlyList<DiffEntry> Entries { get; init; }
}
