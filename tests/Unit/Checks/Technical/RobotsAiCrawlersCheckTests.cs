using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Technical;

public sealed class RobotsAiCrawlersCheckTests() : AuditCheckTestBase(new RobotsAiCrawlersCheck())
{
    protected override AuditContext Passing() => WithRobotsTxt("User-agent: GPTBot\nDisallow: /admin");

    protected override AuditContext Failing() => WithRobotsTxt("User-agent: GPTBot\nDisallow: /");
}
