using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.OnPage;

public sealed class DescriptionExistsCheckTests() : AuditCheckTestBase(new DescriptionExistsCheck())
{
    protected override AuditContext Passing() => WithHtml("<meta name=description content='Hello'>");

    protected override AuditContext Failing() => WithHtml("<meta name=description content='  '>");
}
