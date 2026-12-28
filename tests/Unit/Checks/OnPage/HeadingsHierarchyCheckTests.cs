using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.OnPage;

public sealed class HeadingsHierarchyCheckTests() : AuditCheckTestBase(new HeadingsHierarchyCheck())
{
    protected override AuditContext Passing() => WithHtml("<h1>A</h1><h2>B</h2>");

    protected override AuditContext Failing() => WithHtml("<h1>A</h1><h3>B</h3>");
}
