using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Technical;

public sealed class MetaRobotsNoindexCheckTests() : AuditCheckTestBase(new MetaRobotsNoindexCheck())
{
    protected override AuditContext Passing() => WithHtml("<meta name=robots content='index,follow'>");

    protected override AuditContext Failing() => WithHtml("<meta name=robots content='noindex,follow'>");
}
