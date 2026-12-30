using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Finds pages that no other page links to.</summary>
public sealed class OrphanPagesCheck : LinkGraphCheckBase
{
    public override string Id => "tech.links.orphans";
    public override string Title => "Pages without internal links";
    public override string Description => "Finds published pages that no other page links to";
    public override string Recommendation => "Link to the listed pages from a related page or a menu";

    private protected override void Inspect(LinkGraph.Page page, Violations found)
    {
        if (page.Sources.Count == 0) found.Add(page.Url, null, "No page links to {0}", page.Url);
    }
}
