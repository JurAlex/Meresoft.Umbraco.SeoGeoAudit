using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Finds pages that are far from the home page.</summary>
public sealed class PageDepthCheck : LinkGraphCheckBase
{
    private const int MaxDepth = 3;

    public override string Id => "tech.links.depth";
    public override string Title => "Click depth";
    public override string Description => "Finds pages more than three clicks away from the home page";
    public override string Recommendation => "Link to the listed pages from a page closer to the home page";

    private protected override void Inspect(LinkGraph.Page page, Violations found)
    {
        if (page.Depth > MaxDepth) found.Add(page.Url, $"{page.Depth} clicks", "{0} is {1} clicks away from the home page", page.Url, page.Depth);
        // A page without any links has its own finding.
        else if (page.Depth == null && page.Sources.Count > 0)
            found.Add(page.Url, "no path from the home page", "No path leads from the home page to {0}", page.Url);
    }
}
