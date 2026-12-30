using Umbraco.Cms.Core.Models.PublishedContent;

namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions;

/// <summary>Page and services available to an audit check.</summary>
public sealed class AuditContext
{
    internal string? ProfileName { get; init; }

    /// <summary>Published content, if available.</summary>
    public IPublishedContent? Page { get; init; }

    /// <summary>URL under evaluation.</summary>
    public required string Url { get; init; }

    /// <summary>Culture of the content under evaluation.</summary>
    public required string Culture { get; init; }

    /// <summary>Domain of the audited site.</summary>
    public required string SiteDomain { get; init; }

    /// <summary>HTTP client for the check.</summary>
    public required HttpClient Http { get; init; }

    /// <summary>Services available during execution.</summary>
    public required IServiceProvider Services { get; init; }

    /// <summary>Effective threshold values by key.</summary>
    public required IReadOnlyDictionary<string, string> Thresholds { get; init; }
}
