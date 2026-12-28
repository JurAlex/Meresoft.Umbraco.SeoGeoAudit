using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Performance;

public sealed class DomSizeCheckTests() : AuditCheckTestBase(new DomSizeCheck())
{
    protected override AuditContext Passing() => Document(1500);

    protected override AuditContext Failing() => Document(1501);

    private static AuditContext Document(int nodes)
    {
        // The parser also counts html, head and body.
        var children = string.Concat(Enumerable.Repeat("<span></span>", nodes - 3));
        return WithHtml($"<html><head></head><body>{children}</body></html>");
    }
}
