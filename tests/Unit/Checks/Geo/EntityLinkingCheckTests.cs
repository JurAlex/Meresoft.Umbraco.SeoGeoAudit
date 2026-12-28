using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Geo;

public sealed class EntityLinkingCheckTests() : AuditCheckTestBase(new EntityLinkingCheck())
{
    protected override AuditContext Passing() =>
        WithHtml("""
            <script type="application/ld+json">
            {"@type":"Organization","sameAs":["https://github.com/acme","https://www.linkedin.com/company/acme"]}
            </script>
            """);

    protected override AuditContext Failing() =>
        WithHtml("""
            <script type="application/ld+json">
            {"@type":"Organization","sameAs":["https://github.com/acme","https://github.com/acme"]}
            </script>
            """);
}
