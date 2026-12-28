using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Technical;

public sealed class RobotsSitemapLinkCheckTests() : AuditCheckTestBase(new RobotsSitemapLinkCheck())
{
    protected override AuditContext Passing() => WithRobotsTxt("Sitemap: https://example.test/sitemap.xml");

    protected override AuditContext Failing() => WithRobotsTxt("Sitemap: /sitemap.xml");
}
