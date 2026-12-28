using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Schema;

public sealed class SameasCheckTests() : AuditCheckTestBase(new SameasCheck())
{
    protected override AuditContext Passing() =>
        WithHtml("""
            <script type="application/ld+json">
            {"@type":"Person","sameAs":["https://profile.test/ada"]}
            </script>
            """);

    protected override AuditContext Failing() =>
        WithHtml("""
            <script type="application/ld+json">
            {"@type":"Person","sameAs":["/ada"]}
            </script>
            """);
}
