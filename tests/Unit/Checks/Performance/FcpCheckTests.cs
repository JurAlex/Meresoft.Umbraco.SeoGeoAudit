using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.PageSpeedFixture;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Performance;

public sealed class FcpCheckTests() : AuditCheckTestBase(new FcpCheck())
{
    protected override AuditContext Passing() => PageSpeed(Limits);

    protected override AuditContext Failing() => PageSpeed(PsiResult.Empty, Limits with { Fcp = 1.81m });

    protected override AuditContext Error() => PageSpeed(null);
}
