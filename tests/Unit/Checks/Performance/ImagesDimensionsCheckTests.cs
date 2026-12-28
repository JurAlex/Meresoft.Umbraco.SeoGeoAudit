using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Performance;

public sealed class ImagesDimensionsCheckTests() : AuditCheckTestBase(new ImagesDimensionsCheck())
{
    protected override AuditContext Passing() => WithHtml("<img src='/a' width='20' height='10'><img src='/b' style='aspect-ratio: 2/1'>");

    protected override AuditContext Failing() => WithHtml("<img src='/a' width='20'>");
}
