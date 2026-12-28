using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.OnPage;

public sealed class LinksNofollowInternalCheckTests() : AuditCheckTestBase(new LinksNofollowInternalCheck())
{
    protected override AuditContext Passing() => WithHtml("<a href='https://other.test' rel=nofollow>External</a>");

    protected override AuditContext Failing() => WithHtml("<a href='/a' rel='ugc nofollow'>Alpha</a>");
}
