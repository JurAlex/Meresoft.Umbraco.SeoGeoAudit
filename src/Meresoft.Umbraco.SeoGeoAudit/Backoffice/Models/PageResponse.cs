namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Models;

/// <summary>A one-based page of results with the total number of matching items.</summary>
public sealed record PageResponse<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize)
{
    public int[]? PriorityCounts { get; init; }
}
