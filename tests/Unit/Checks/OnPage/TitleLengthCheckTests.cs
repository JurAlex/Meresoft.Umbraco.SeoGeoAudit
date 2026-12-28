using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.OnPage;

public sealed class TitleLengthCheckTests() : AuditCheckTestBase(new TitleLengthCheck())
{
    protected override AuditContext Passing() => WithHtml($"<title>{new string('x', 60)}</title>");

    protected override AuditContext Failing() => WithHtml($"<title>{new string('x', 49)}</title>");
}
