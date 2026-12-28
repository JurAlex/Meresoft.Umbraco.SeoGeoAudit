using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Umbraco.Cms.Core.Models;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.UmbracoFixture;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Umbraco;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Umbraco;

public sealed class ContentSeoFieldsEmptyCheckTests() : AuditCheckTestBase(new ContentSeoFieldsEmptyCheck())
{
    protected override AuditContext Passing() => Article("City guide");

    protected override AuditContext Failing() => Article("   ");

    protected override AuditContext Error() => Site(new ServiceCollection());

    private static AuditContext Article(string title)
    {
        var node = PublishedNode();
        var properties = new PropertyCollection([Property("metaTitle", title)]);
        node.Properties.Returns(properties);
        return Site(new ServiceCollection().AddSingleton(ContentService(node)));
    }
}
