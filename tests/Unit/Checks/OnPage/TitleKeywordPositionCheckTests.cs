using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.OnPage;

public sealed class TitleKeywordPositionCheckTests() : AuditCheckTestBase(new TitleKeywordPositionCheck())
{
    protected override AuditContext Passing() => WithHtml("<title>Travel guide</title><h1>Summer travel</h1>");

    protected override AuditContext Failing() => WithHtml("<title>Travel guide</title><h1>Summer</h1>");
}
