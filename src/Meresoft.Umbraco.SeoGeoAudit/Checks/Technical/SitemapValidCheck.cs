using System.Xml;
using System.Xml.Linq;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Validates the sitemap root and URL set namespace.</summary>
public sealed class SitemapValidCheck : AuditCheckBase
{
    public override string Id => "tech.sitemap.valid";
    public override string Title => "Sitemap XML syntax";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Validates the sitemap root and URL set namespace";
    public override string Recommendation => "Use a sitemapindex or a urlset with the standard sitemap namespace";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var body = await ctx.Http.GetStringAsync($"{ctx.SiteDomain}/sitemap.xml", ct);
        try
        {
            var root = XDocument.Parse(body).Root!;
            if (root.Name.LocalName == "sitemapindex")
                return CheckResult.Pass();
            if (root.Name.LocalName != "urlset")
                return CheckResult.Fail("sitemap.xml invalid: {0}", "expected urlset or sitemapindex");
            return root.Name.NamespaceName.Contains("sitemaps.org/schemas/sitemap", StringComparison.Ordinal)
                ? CheckResult.Pass()
                : CheckResult.Fail("sitemap.xml invalid: {0}", "invalid urlset namespace");
        }
        catch (XmlException ex)
        {
            return CheckResult.Fail("sitemap.xml invalid: {0}", ex.Message);
        }
    }
}
