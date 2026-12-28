using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Schema;

public sealed class ValidationEmptyFieldsCheckTests() : AuditCheckTestBase(new ValidationEmptyFieldsCheck())
{
    protected override AuditContext Passing() =>
        WithHtml("""
            <script type="application/ld+json">
            {"@type":"Organization","name":"Studio","url":"https://example.test"}
            </script>
            """);

    protected override AuditContext Failing() =>
        WithHtml("""
            <script type="application/ld+json">
            {"@type":"Organization","name":"   ","url":"https://example.test"}
            </script>
            """);
}
