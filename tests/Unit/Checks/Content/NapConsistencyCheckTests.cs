using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Content;

public sealed class NapConsistencyCheckTests() : AuditCheckTestBase(new NapConsistencyCheck())
{
    protected override AuditContext Passing() => WithHtml("<header>Call +1 (202) 555-0101</header><footer>Call +12025550101</footer>");

    protected override AuditContext Failing() => WithHtml("<header>Call +1 (202) 555-0101</header><footer>Call +12025550102</footer>");
}
