namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

/// <summary>State of the audit that runs in the current service scope.</summary>
public sealed class RunState
{
    /// <summary>Progress and cancellation. Null for audits without an owner, such as scheduled ones.</summary>
    internal AuditProgress? Progress { get; set; }

    /// <summary>Scores by site and culture. The repository turns them into snapshots when the run completes.</summary>
    internal Dictionary<(int Site, string Culture), AuditScoring> SiteScores { get; } = [];
}
