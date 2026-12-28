using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Schema;

public sealed class BreadcrumblistCheckTests() : AuditCheckTestBase(new BreadcrumblistCheck())
{
    protected override AuditContext Passing() =>
        WithHtml("""
            <script type="application/ld+json">
            {"@graph":[{"@type":"WebPage"},{"@type":"BreadcrumbList","itemListElement":[]}]}
            </script>
            """);

    protected override AuditContext Failing() =>
        WithHtml("""
            <script type="application/ld+json">
            {"@type":"ItemList"}
            </script>
            """);
}
