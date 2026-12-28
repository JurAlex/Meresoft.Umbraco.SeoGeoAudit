using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Geo;

public sealed class LlmsTxtValidCheckTests() : AuditCheckTestBase(new LlmsTxtValidCheck())
{
    protected override AuditContext Passing() => WithHtml("## Guide\n- [Start](/start)");

    protected override AuditContext Failing() => WithHtml("## Guide\n- [Start](ftp://example.test/start)");
}
