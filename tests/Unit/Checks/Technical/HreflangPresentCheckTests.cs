using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Technical;

public sealed class HreflangPresentCheckTests() : AuditCheckTestBase(new HreflangPresentCheck())
{
    protected override AuditContext Passing() => Multilingual("<link rel=alternate hreflang=fr href='/other'>");

    protected override AuditContext Failing() => Multilingual("<link rel=alternate>");

    protected override AuditContext Error() =>
        Create(_ => throw new HttpRequestException("Test network failure"), page: MultilingualPage());
}
