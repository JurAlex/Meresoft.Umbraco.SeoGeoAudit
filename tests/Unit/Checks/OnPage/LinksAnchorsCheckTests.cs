using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.OnPage;

public sealed class LinksAnchorsCheckTests() : AuditCheckTestBase(new LinksAnchorsCheck())
{
    protected override AuditContext Passing() => WithHtml("<a href='/news'>News</a>");

    protected override AuditContext Failing() => WithHtml("<a href='/news'>Click here</a>");
}
