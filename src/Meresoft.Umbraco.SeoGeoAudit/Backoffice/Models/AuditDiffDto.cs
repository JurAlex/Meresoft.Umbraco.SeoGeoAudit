using Meresoft.Umbraco.SeoGeoAudit.Abstractions;

namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Models;

/// <summary>Counts and individual findings for a run comparison.</summary>
public sealed record AuditDiffDto(Guid FromRunId, Guid ToRunId, int NewIssues, int ResolvedIssues,
    int PersistentIssues, IReadOnlyList<DiffEntry> Entries)
{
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

    /// <summary>Number of all changes. Entries holds one page of them.</summary>
    public int TotalEntries { get; init; }
    public bool DifferentScopes { get; init; }
    public int FromScoreVersion { get; init; }
    public int ToScoreVersion { get; init; }
    public bool DifferentScoreVersions => FromScoreVersion != ToScoreVersion;
}
