using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Performance;

public sealed class CssBlockingCheckTests() : AuditCheckTestBase(new CssBlockingCheck())
{
    protected override AuditContext Passing() => Styles(3);

    protected override AuditContext Failing() => Styles(4);

    private static AuditContext Styles(int count) =>
        WithHtml("<head>" + string.Concat(Enumerable.Range(1, count)
            .Select(i => $"<link rel='stylesheet' href='/{i}.css'>")) + "</head>");
}
