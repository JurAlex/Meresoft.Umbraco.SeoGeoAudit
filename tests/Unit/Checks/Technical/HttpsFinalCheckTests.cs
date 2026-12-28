using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Technical;

public sealed class HttpsFinalCheckTests() : AuditCheckTestBase(new HttpsFinalCheck())
{
    protected override AuditContext Passing() => Empty();

    protected override AuditContext Failing() => Create(_ => Response(""), url: "http://example.test/page");
}
