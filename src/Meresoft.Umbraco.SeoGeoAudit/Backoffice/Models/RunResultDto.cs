using Meresoft.Umbraco.SeoGeoAudit.Abstractions;

namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Models;

/// <summary>One check result for a document or site.</summary>
public sealed record RunResultDto(Guid Id, Guid AuditRunId, string CheckId, string Category, string Severity,
    string Status, string? Message, string? PageUrl, int? DocumentId, string? DetailsJson, long DurationMs)
{
    public string? DocumentType { get; init; }
    public string OriginalStatus => Status == nameof(AuditStatus.Ignored) ? nameof(AuditStatus.Failed) : Status;
    public string? Priority { get; init; }
    public string? ResolutionTarget { get; init; }
    public string? EditorVariant { get; init; }
    public string? EditorField { get; init; }
    public string? Scope { get; init; }
    public Guid? DocumentKey { get; init; }
    public int? SiteId { get; init; }
    public string? Culture { get; init; }
    public string? Profile { get; init; }
    public bool Diagnostic => Engine.CheckScopes.Diagnostic(CheckId);

    /// <summary>How far a decision to ignore this finding may reach. Empty when it cannot be ignored.</summary>
    public string[] IgnoreScopes => Status == nameof(AuditStatus.Failed) && SiteId != null ? Data.IgnoreRule.Scopes(CheckId, DocumentId) : [];

    internal static RunResultDto From(AuditRunCheckResult r, string? field = null, bool canOpen = false) => new(r.Id, r.AuditRunId, r.CheckId,
        r.Category.ToString(), r.Severity.ToString(), r.Status.ToString(), Engine.CheckScopes.Retired(r.CheckId) ? null : r.Message, r.PageUrl, r.DocumentId,
        Engine.CheckScopes.Retired(r.CheckId) ? null : r.DetailsJson, r.DurationMs) {
            Priority = Engine.FindingClassification.Priority(r.Status, r.Severity),
            ResolutionTarget = Engine.FindingClassification.Target(r, field),
            EditorField = canOpen && Engine.FindingClassification.Target(r, field) == "Umbraco" ? field : null
        };
}
