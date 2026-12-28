using Microsoft.Extensions.DependencyInjection;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.UmbracoFixture;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Umbraco;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Umbraco;

public sealed class DoctypeNoTemplateCheckTests() : AuditCheckTestBase(new DoctypeNoTemplateCheck())
{
    protected override AuditContext Passing() => WithoutTemplate(5);

    protected override AuditContext Failing() => WithoutTemplate(6);

    protected override AuditContext Error() => Site(new ServiceCollection());

    private static AuditContext WithoutTemplate(int count)
    {
        var nodes = Enumerable.Range(1, count).Select(PublishedNode).ToArray();
        return Site(new ServiceCollection().AddSingleton(ContentService(nodes)));
    }
}
