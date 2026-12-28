using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Technical;

public sealed class SitemapExistsCheckTests() : AuditCheckTestBase(new SitemapExistsCheck())
{
    protected override AuditContext Passing() => WithSitemap(OtherPageMap);

    protected override AuditContext Failing() => WithHtml("Not XML");
}
