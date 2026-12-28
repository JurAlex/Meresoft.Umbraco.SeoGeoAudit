using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Schema;

public sealed class ProductCheckTests() : AuditCheckTestBase(new ProductCheck())
{
    protected override AuditContext Passing() =>
        WithHtml("""
            <span itemprop="price">25</span>
            <script type="application/ld+json">
            {"@type":"Product"}
            </script>
            """);

    protected override AuditContext Failing() =>
        WithHtml("""
            <span itemprop="price">25</span>
            <script type="application/ld+json">
            {"@type":"WebPage"}
            </script>
            """);
}
