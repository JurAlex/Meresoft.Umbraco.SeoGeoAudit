using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Technical;

public sealed class CanonicalConflictCheckTests() : AuditCheckTestBase(new CanonicalConflictCheck())
{
    protected override AuditContext Passing() => WithHtml("<link rel=canonical href='/page'><meta property='og:url' content='/page'>");

    protected override AuditContext Failing() => WithHtml("<link rel=canonical href='/page'><meta property='og:url' content='/other'>");
}
