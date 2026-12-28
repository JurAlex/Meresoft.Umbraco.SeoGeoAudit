using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Content;

public sealed class FaqBlockCheckTests() : AuditCheckTestBase(new FaqBlockCheck())
{
    protected override AuditContext Passing() => WithHtml("<details><summary>How do I order?</summary>Call us.</details>");

    protected override AuditContext Failing() => WithHtml("<details><summary>Order details</summary>Call us.</details>");
}
