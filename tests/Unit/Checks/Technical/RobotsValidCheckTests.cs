using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Technical;

public sealed class RobotsValidCheckTests() : AuditCheckTestBase(new RobotsValidCheck())
{
    protected override AuditContext Passing() => WithRobotsTxt("# Rules\nUser-agent: *\nAllow: /");

    protected override AuditContext Failing() => WithRobotsTxt("User-agent: *\nInvalid: /");
}
