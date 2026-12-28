using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.PageSpeedFixture;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Performance;

public sealed class ClsCheckTests() : AuditCheckTestBase(new ClsCheck())
{
    protected override AuditContext Passing() => PageSpeed(Limits);

    protected override AuditContext Failing() => PageSpeed(PsiResult.Empty, Limits with { Cls = 0.101m });

    protected override AuditContext Error() => PageSpeed(null);
}
