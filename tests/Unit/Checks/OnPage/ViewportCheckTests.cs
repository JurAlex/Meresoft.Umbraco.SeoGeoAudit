using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.OnPage;

public sealed class ViewportCheckTests() : AuditCheckTestBase(new ViewportCheck())
{
    protected override AuditContext Passing() => WithHtml("<meta name=viewport content='width=device-width, initial-scale=1'>");

    protected override AuditContext Failing() => WithHtml("<meta name=viewport content='width=960'>");
}
