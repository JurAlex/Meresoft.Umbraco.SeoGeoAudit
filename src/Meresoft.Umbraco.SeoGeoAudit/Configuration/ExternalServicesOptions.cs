namespace Meresoft.Umbraco.SeoGeoAudit.Configuration;

/// <summary>Provider models and site assignments managed by the host, without credentials.</summary>
public sealed class ExternalServicesOptions
{
    public Dictionary<int, SiteIntegration> Sites { get; set; } = [];

    internal KeyValuePair<int, SiteIntegration>? Match(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http")) return null;
        var matches = Sites.Where(s => s.Key > 0 && uri.IdnHost.Equals(s.Value.Domain, StringComparison.OrdinalIgnoreCase))
            .Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    /// <summary>The site has a Business Profile location and its domain belongs to no other site.</summary>
    internal bool HasLocation(int siteId) => Sites.TryGetValue(siteId, out var target) &&
        Integrations.BusinessProfile.BusinessProfileClient.Valid(target) && Match($"https://{target.Domain}/")?.Key == siteId;
}

/// <summary>Exact host and provider resources assigned to an Umbraco root.</summary>
public sealed class SiteIntegration
{
    public string Domain { get; set; } = "";
    public string SearchConsoleProperty { get; set; } = "";
    public string BusinessLocation { get; set; } = "";
}
