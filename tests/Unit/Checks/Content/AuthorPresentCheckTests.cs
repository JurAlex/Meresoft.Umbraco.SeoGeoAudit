using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Content;

public sealed class AuthorPresentCheckTests() : AuditCheckTestBase(new AuthorPresentCheck())
{
    protected override AuditContext Passing() => WithHtml("<meta name='author' content='Ada Wood'>");

    protected override AuditContext Failing() => WithHtml("<meta name='author' content='  '>");
}
