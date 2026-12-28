using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.OnPage;

public sealed class TitleExistsCheckTests() : AuditCheckTestBase(new TitleExistsCheck())
{
    protected override AuditContext Passing() => WithHtml("<title>News</title>");

    protected override AuditContext Failing() => WithHtml("<title> </title>");
}
