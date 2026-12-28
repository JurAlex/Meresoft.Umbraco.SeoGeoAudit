using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Technical;

public sealed class HttpsMixedContentCheckTests() : AuditCheckTestBase(new HttpsMixedContentCheck())
{
    protected override AuditContext Passing() => WithHtml("<img src='/a'>");

    protected override AuditContext Failing() => WithHtml("<img src='http://example.test/a'>");
}
