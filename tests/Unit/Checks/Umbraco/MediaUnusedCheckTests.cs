using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Umbraco.Cms.Core.Models;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.UmbracoFixture;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Umbraco;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Umbraco;

public sealed class MediaUnusedCheckTests() : AuditCheckTestBase(new MediaUnusedCheck())
{
    protected override AuditContext Passing() => Gallery("[1,2,3,4]");

    protected override AuditContext Failing() => Gallery("[1,2,3]");

    protected override AuditContext Error() => Site(new ServiceCollection());

    private static AuditContext Gallery(string references)
    {
        var images = Enumerable.Range(1, 5).Select(Image).ToArray();
        var node = PublishedNode();
        var properties = new PropertyCollection([Property("gallery", references)]);
        node.Properties.Returns(properties);
        return Site(new ServiceCollection().AddSingleton(MediaService(images)).AddSingleton(ContentService(node)));
    }
}
