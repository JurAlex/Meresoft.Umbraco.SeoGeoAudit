using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.OnPage;

public sealed class LinksInternalCountCheckTests() : AuditCheckTestBase(new LinksInternalCountCheck())
{
    protected override AuditContext Passing() => WithHtml("<a href='/a'>Alpha</a><a href='/b'>Beta</a><a href='/c'>Gamma</a>");

    protected override AuditContext Failing() => WithHtml("<a href='/a'>Alpha</a><a href='/b'>Beta</a><a href='https://other.test'>Other</a>");
}
