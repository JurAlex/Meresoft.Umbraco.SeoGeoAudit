using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Content;

public sealed class FrontLoadingCheckTests() : AuditCheckTestBase(new FrontLoadingCheck())
{
    protected override AuditContext Passing() => WithHtml("<main><p>We opened 12 new stores this year.</p></main>");

    protected override AuditContext Failing() => WithHtml("<main><p>Here is our annual progress report.</p><p>We opened 12 stores.</p></main>");
}
