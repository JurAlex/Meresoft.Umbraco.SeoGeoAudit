using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.OnPage;

public sealed class TitleUniqueCheckTests() : AuditCheckTestBase(new TitleUniqueCheck())
{
    protected override AuditContext Passing() => WithOtherPage("<title>News</title>", "<title>Home</title>");

    protected override AuditContext Failing() => WithOtherPage("<title>News</title>", "<title>NEWS</title>");
}
