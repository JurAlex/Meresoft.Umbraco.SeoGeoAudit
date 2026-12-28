using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Schema;

public sealed class LocalbusinessCheckTests() : AuditCheckTestBase(new LocalbusinessCheck())
{
    protected override AuditContext Passing() =>
        WithHtml("""
            <address>123 Main Street</address>
            <script type="application/ld+json">
            {"@type":"LocalBusiness"}
            </script>
            """);

    protected override AuditContext Failing() =>
        WithHtml("""
            <address>123 Main Street</address>
            <script type="application/ld+json">
            {"@type":"WebPage"}
            </script>
            """);
}
