using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Schema;

public sealed class JsonldFormatCheckTests() : AuditCheckTestBase(new JsonldFormatCheck())
{
    protected override AuditContext Passing() =>
        WithHtml("""
            <script type="application/ld+json">
            {"@type":"WebSite"}
            </script>
            """);

    protected override AuditContext Failing() => WithHtml("<div itemscope itemtype=\"https://schema.org/WebSite\">Example</div>");
}
