using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.OnPage;

public sealed class DescriptionLengthCheckTests() : AuditCheckTestBase(new DescriptionLengthCheck())
{
    protected override AuditContext Passing() => WithHtml($"<meta name=description content='{new string('a', 120)}'>");

    protected override AuditContext Failing() => WithHtml($"<meta name=description content='{new string('a', 161)}'>");
}
