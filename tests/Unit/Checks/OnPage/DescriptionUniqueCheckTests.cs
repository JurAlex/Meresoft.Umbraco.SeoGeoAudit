using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.OnPage;

public sealed class DescriptionUniqueCheckTests() : AuditCheckTestBase(new DescriptionUniqueCheck())
{
    protected override AuditContext Passing() => WithOtherPage("<meta name=description content='First'>", "<meta name=description content='Second'>");

    protected override AuditContext Failing() => WithOtherPage("<meta name=description content='First'>", "<meta name=description content='first'>");
}
