using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.OnPage;

public sealed class H1UniqueCheckTests() : AuditCheckTestBase(new H1UniqueCheck())
{
    protected override AuditContext Passing() => WithHtml("<h1>Home</h1>");

    protected override AuditContext Failing() => WithHtml("<h1>Home</h1><h1>News</h1>");
}
