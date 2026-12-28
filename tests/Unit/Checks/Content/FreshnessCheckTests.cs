using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Content;

public sealed class FreshnessCheckTests() : AuditCheckTestBase(new FreshnessCheck())
{
    protected override AuditContext Passing() => Article(DateTime.UtcNow.AddMonths(-1));

    protected override AuditContext Failing() => Article(DateTime.UtcNow.AddMonths(-13));

    private static AuditContext Article(DateTime modified) => WithHtml($"""
        <meta property="article:published_time" content="2000-01-01">
        <meta property="article:modified_time" content="{modified:O}">
        """);
}
