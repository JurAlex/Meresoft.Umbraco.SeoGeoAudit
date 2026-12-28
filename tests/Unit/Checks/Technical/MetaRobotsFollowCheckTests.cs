using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Technical;

public sealed class MetaRobotsFollowCheckTests() : AuditCheckTestBase(new MetaRobotsFollowCheck())
{
    protected override AuditContext Passing() => WithHtml("<a href='https://other.test' rel=nofollow>External</a>");

    protected override AuditContext Failing() => WithHtml("<a href='/page' rel=nofollow>Internal</a>");
}
