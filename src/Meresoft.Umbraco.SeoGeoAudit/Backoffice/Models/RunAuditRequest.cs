namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Models;

/// <summary>Scope and check selection for a manual run.</summary>
public sealed record RunAuditRequest(int? SiteId = null, string? Culture = null, bool Full = true,
    bool IncludePerformance = false, bool IncludeGeo = false, string[]? OnlyChecks = null);
