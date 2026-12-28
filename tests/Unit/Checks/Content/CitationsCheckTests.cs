using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Content;

public sealed class CitationsCheckTests() : AuditCheckTestBase(new CitationsCheck())
{
    protected override AuditContext Passing() => Article("https://source.test/report");

    protected override AuditContext Failing() => Article("https://example.test/report");

    private static AuditContext Article(string url)
    {
        var words = string.Join(' ', Enumerable.Repeat("evidence", 500));
        return WithHtml($"<article>{words} <a href='{url}'>Source</a></article>");
    }
}
