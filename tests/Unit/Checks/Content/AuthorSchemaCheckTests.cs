using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Content;

public sealed class AuthorSchemaCheckTests() : AuditCheckTestBase(new AuthorSchemaCheck())
{
    protected override AuditContext Passing() =>
        WithHtml("""
            <script type="application/ld+json">
            {"@type":"Article","author":{"@type":"Person","name":"Ada Wood"}}
            </script>
            """);

    protected override AuditContext Failing() =>
        WithHtml("""
            <script type="application/ld+json">
            [{"@type":"Article"},{"@type":"Person","name":"Ada Wood"}]
            </script>
            """);
}
