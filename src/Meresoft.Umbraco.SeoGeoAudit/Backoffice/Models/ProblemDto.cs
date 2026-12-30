namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Models;

/// <summary>Problems of one run, the most important first.</summary>
public sealed record ProblemsResponse(IReadOnlyList<ProblemDto> Items);

/// <summary>One check that failed, or could not run, in one or more places.</summary>
/// <param name="Count">Number of affected pages or sites.</param>
/// <param name="Cause">Layout, Template or Pages. Null for site checks and runs without recorded document types.</param>
/// <param name="PlaceCount">Number of affected document type and template pairs. Places lists the largest of them.</param>
public sealed record ProblemDto(string CheckId, string Category, string Severity, string Status, string? Priority, bool Diagnostic,
    string? Scope, int Count, string? Cause, int PlaceCount, IReadOnlyList<ProblemPlace> Places);

/// <summary>Pages of one document type and template. Template ID 0 means that the pages have no template.</summary>
public sealed record ProblemPlace(string DocumentType, int TemplateId, string? Template, int Affected, int Checked);

/// <summary>One group of matching findings and its distinct affected page URLs.</summary>
public sealed record FindingGroup(string? Url, string? DocumentType, int? TemplateId, string? Template,
    int Pages, int Occurrences);
