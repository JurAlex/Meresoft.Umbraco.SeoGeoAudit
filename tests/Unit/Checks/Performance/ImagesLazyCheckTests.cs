using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Performance;

public sealed class ImagesLazyCheckTests() : AuditCheckTestBase(new ImagesLazyCheck())
{
    protected override AuditContext Passing() => WithHtml("<img><img><img><img loading='lazy'>");

    protected override AuditContext Failing() => WithHtml("<img><img><img><img loading='eager'>");
}
