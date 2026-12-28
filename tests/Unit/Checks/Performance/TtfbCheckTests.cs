using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.PageSpeedFixture;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Performance;

public sealed class TtfbCheckTests() : AuditCheckTestBase(new TtfbCheck())
{
    protected override AuditContext Passing() => PageSpeed(Limits);

    protected override AuditContext Failing() => PageSpeed(PsiResult.Empty, Limits with { Ttfb = 0.81m });

    protected override AuditContext Error() => PageSpeed(null);
}
