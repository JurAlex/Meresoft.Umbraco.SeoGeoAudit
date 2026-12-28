using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Technical;

public sealed class SitemapIndexBloatCheckTests() : AuditCheckTestBase(new SitemapIndexBloatCheck())
{
    protected override AuditContext Passing() => WithOtherPage("", "<meta name=robots content=index>");

    protected override AuditContext Failing() => WithOtherPage("", "<meta name=robots content=noindex>");
}
