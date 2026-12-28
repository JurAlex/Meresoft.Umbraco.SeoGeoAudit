using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Technical;

public sealed class SitemapValidCheckTests() : AuditCheckTestBase(new SitemapValidCheck())
{
    protected override AuditContext Passing() => WithSitemap("<urlset xmlns='http://www.sitemaps.org/schemas/sitemap/0.9'/>");

    protected override AuditContext Failing() => WithSitemap("<urlset/>");
}
