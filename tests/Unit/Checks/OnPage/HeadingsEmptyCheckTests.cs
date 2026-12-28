using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.OnPage;

public sealed class HeadingsEmptyCheckTests() : AuditCheckTestBase(new HeadingsEmptyCheck())
{
    protected override AuditContext Passing() => WithHtml("<h2>About</h2>");

    protected override AuditContext Failing() => WithHtml("<h2>  </h2>");
}
