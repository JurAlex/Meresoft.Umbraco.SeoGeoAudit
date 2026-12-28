using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Content;

public sealed class ThinCheckTests() : AuditCheckTestBase(new ThinCheck())
{
    protected override AuditContext Passing() => Article(300);

    protected override AuditContext Failing() => Article(299);

    private static AuditContext Article(int count)
    {
        var words = string.Join(' ', Enumerable.Repeat("article", count));
        return WithHtml($"<nav>Home About</nav><main>{words}</main>");
    }
}
