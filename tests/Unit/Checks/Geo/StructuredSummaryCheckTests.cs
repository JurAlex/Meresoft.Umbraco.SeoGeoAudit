using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Geo;

public sealed class StructuredSummaryCheckTests() : AuditCheckTestBase(new StructuredSummaryCheck())
{
    protected override AuditContext Passing() => Article("<section class='summary'>Summary</section>");

    protected override AuditContext Failing() => Article("");

    private static AuditContext Article(string summary) =>
        WithHtml($"<main>{summary}<p>{string.Join(' ', Enumerable.Repeat("word", 1001))}</p></main>");
}
