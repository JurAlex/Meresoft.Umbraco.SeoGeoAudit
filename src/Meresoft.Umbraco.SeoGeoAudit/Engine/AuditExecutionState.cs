namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

/// <summary>Shares progress and per-site scores within one audit scope.</summary>
public sealed class AuditExecutionState
{
    internal AuditProgress? Progress { get; set; }
    internal Dictionary<(int Site, string Culture), AuditScoring> SiteScores { get; } = [];
}
