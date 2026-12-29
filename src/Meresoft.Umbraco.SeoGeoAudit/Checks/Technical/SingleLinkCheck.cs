using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Finds pages that depend on a single link.</summary>
public sealed class SingleLinkCheck : LinkGraphCheckBase
{
    public override string Id => "tech.links.inbound";
    public override string Title => "Pages with a single internal link";
    public override string Description => "Finds pages that only one other page links to";
    public override string Recommendation => "Add links to important pages of the list from related pages";

    private protected override void Inspect(LinkGraph.Page page, Violations found)
    {
        if (page.Sources.Count == 1) found.Add(page.Url, "from " + page.Sources.First(), "Only one page links to {0}", page.Url);
    }
}
