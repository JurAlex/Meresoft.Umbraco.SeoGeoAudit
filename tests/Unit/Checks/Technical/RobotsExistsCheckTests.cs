using System.Net;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Technical;

public sealed class RobotsExistsCheckTests() : AuditCheckTestBase(new RobotsExistsCheck())
{
    protected override AuditContext Passing() => WithRobotsTxt("User-agent: *");

    protected override AuditContext Failing() => WithHttpResponse(HttpStatusCode.NotFound, "Missing");
}
