using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Content;

public sealed class QuestionHeadingsCheckTests() : AuditCheckTestBase(new QuestionHeadingsCheck())
{
    protected override AuditContext Passing() => WithHtml("<h1>Ordering</h1><h2>How to order</h2><h3>Shipping</h3>");

    protected override AuditContext Failing() => WithHtml("<h1>Ordering</h1><h2>Orders</h2><h3>Shipping</h3>");
}
