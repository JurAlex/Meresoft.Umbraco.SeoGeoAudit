using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Performance;

public sealed class NoJsContentAccessibleCheckTests() : AuditCheckTestBase(new NoJsContentAccessibleCheck())
{
    protected override AuditContext Passing() => Shell(200);

    protected override AuditContext Failing() => Shell(199);

    private static AuditContext Shell(int length) =>
        WithHtml($"<main id='app'>{new string('x', length)}<script>render()</script></main>");
}
