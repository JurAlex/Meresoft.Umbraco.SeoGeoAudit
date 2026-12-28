using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Technical;

public sealed class CanonicalSelfCheckTests() : AuditCheckTestBase(new CanonicalSelfCheck())
{
    protected override AuditContext Passing() => WithHtml("<link rel=canonical href='/page'>");

    protected override AuditContext Failing() => WithHtml("<link rel=canonical href='/other'>");
}
