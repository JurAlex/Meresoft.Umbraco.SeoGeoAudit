using Meresoft.Umbraco.SeoGeoAudit.Abstractions;

namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Models;

/// <summary>Counts and individual findings for a run comparison.</summary>
public sealed record AuditDiffDto(Guid FromRunId, Guid ToRunId, int NewIssues, int ResolvedIssues,
    int PersistentIssues, IReadOnlyList<DiffEntry> Entries)
{
    public bool DifferentScopes { get; init; }
    public int FromScoreVersion { get; init; }
    public int ToScoreVersion { get; init; }
    public bool DifferentScoreVersions => FromScoreVersion != ToScoreVersion;
}
