using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Geo;

public sealed class AiCrawlersAllowedCheckTests() : AuditCheckTestBase(new AiCrawlersAllowedCheck())
{
    protected override AuditContext Passing() => WithRobotsTxt("User-agent: GPTBot\nDisallow: /private");

    protected override AuditContext Failing() => WithRobotsTxt("User-agent: *\nDisallow: /");
}
