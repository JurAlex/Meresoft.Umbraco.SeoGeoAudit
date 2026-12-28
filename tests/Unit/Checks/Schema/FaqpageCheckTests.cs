using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Schema;

public sealed class FaqpageCheckTests() : AuditCheckTestBase(new FaqpageCheck())
{
    protected override AuditContext Passing() =>
        WithHtml("""
            <details><summary>How do I order?</summary>Call us.</details>
            <script type="application/ld+json">
            {"@type":"FAQPage"}
            </script>
            """);

    protected override AuditContext Failing() =>
        WithHtml("""
            <details><summary>How do I order?</summary>Call us.</details>
            <script type="application/ld+json">
            {"@type":"WebPage"}
            </script>
            """);
}
