using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.OnPage;

public sealed class BreadcrumbsCheckTests() : AuditCheckTestBase(new BreadcrumbsCheck())
{
    protected override AuditContext Passing() => WithHtml("<nav aria-label='breadcrumb'>Home</nav>");

    protected override AuditContext Failing() => WithHtml("<nav>Home</nav>");
}
