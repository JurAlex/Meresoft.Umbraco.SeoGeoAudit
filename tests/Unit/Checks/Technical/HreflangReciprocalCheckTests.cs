using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Technical;

public sealed class HreflangReciprocalCheckTests() : AuditCheckTestBase(new HreflangReciprocalCheck())
{
    protected override AuditContext Passing() => WithOtherPage("<link rel=alternate hreflang=fr href='/other'>", "<link rel=alternate hreflang=en-US href='/page'>");

    protected override AuditContext Failing() => WithOtherPage("<link rel=alternate hreflang=fr href='/other'>", "<link rel=alternate hreflang=en-US href='/wrong'>");
}
