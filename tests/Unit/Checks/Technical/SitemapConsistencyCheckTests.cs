using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.Routing;
using Umbraco.Cms.Core.Web;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Technical;

public sealed class SitemapConsistencyCheckTests() : AuditCheckTestBase(new SitemapConsistencyCheck())
{
    protected override AuditContext Passing() => Route(true);

    protected override AuditContext Failing() => Route(false);

    protected override AuditContext Error() => Route(true, "<broken>");

    private static AuditContext Route(bool published, string sitemap = OtherPageMap)
    {
        var factory = Substitute.For<IUmbracoContextFactory>();
        factory.EnsureUmbracoContext().Returns(_ => new UmbracoContextReference(
            Substitute.For<IUmbracoContext>(), false, Substitute.For<IUmbracoContextAccessor>()));
        var page = Substitute.For<IPublishedContent>();
        page.IsPublished("en-US").Returns(published);
        var request = Substitute.For<IPublishedRequest>();
        request.Culture.Returns("en-US");
        request.PublishedContent.Returns(page);
        var router = Substitute.For<IPublishedRouter>();
        var builder = Substitute.For<IPublishedRequestBuilder>();
        router.CreateRequestAsync(Arg.Any<Uri>()).Returns(builder);
        router.RouteRequestAsync(builder, Arg.Any<RouteRequestOptions>()).Returns(request);
        var services = new ServiceCollection().AddSingleton(factory).AddSingleton(router);
        return Create(_ => Response(sitemap, "application/xml"), services);
    }
}
