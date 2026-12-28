using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Geo;

public sealed class QuotesDataBackedCheckTests() : AuditCheckTestBase(new QuotesDataBackedCheck())
{
    protected override AuditContext Passing() => Article("10 20 30");

    protected override AuditContext Failing() => Article("10 20");

    private static AuditContext Article(string facts) =>
        WithHtml($"<main>{string.Join(' ', Enumerable.Repeat("data", 500))} {facts}</main>");
}
