using Microsoft.Extensions.DependencyInjection;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.Extensions.Options;
using NSubstitute;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.Routing;
using Umbraco.Cms.Core.Services.Navigation;
using Umbraco.Cms.Core.Web;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.UmbracoFixture;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Umbraco;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Umbraco;

public sealed class ExcludePathsAppliedCheckTests() : AuditCheckTestBase(new ExcludePathsAppliedCheck())
{
    protected override AuditContext Passing() => Tree("/private/page");

    protected override AuditContext Failing() => Tree("/private-other/page");

    protected override AuditContext Error() => Site(new ServiceCollection());

    private static AuditContext Tree(string path)
    {
        var options = new SeoGeoAuditOptions();
        options.Scope.ExcludePaths = ["/private"];
        var page = MultilingualPage();
        var key = Guid.NewGuid();
        page.Key.Returns(key);
        page.TemplateId.Returns(1);
        page.IsPublished(Arg.Any<string>()).Returns(true);
        page.ContentType.ItemType.Returns(PublishedItemType.Content);
        page.ContentType.Alias.Returns("article");
        var context = Substitute.For<IUmbracoContext>();
        context.Content!.GetByIdAsync(1).Returns(page);
        context.Content.GetByIdAsync(key).Returns(page);
        var factory = Substitute.For<IUmbracoContextFactory>();
        factory.EnsureUmbracoContext().Returns(_ =>
            new UmbracoContextReference(context, false, Substitute.For<IUmbracoContextAccessor>()));
        var navigation = Substitute.For<IDocumentNavigationQueryService>();
        navigation.TryGetRootKeys(out Arg.Any<IEnumerable<Guid>>()).Returns(call =>
        {
            call[0] = new[] { key };
            return true;
        });
        var urls = Substitute.For<IPublishedUrlProvider>();
        urls.GetUrl(page, UrlMode.Absolute, Arg.Any<string>(), Arg.Any<Uri>()).Returns("https://example.test" + path);
        var services = new ServiceCollection().AddOptions()
            .AddSingleton(Substitute.For<global::Umbraco.Cms.Core.Services.IDomainService>())
            .AddSingleton(Options.Create(options)).AddSingleton(factory).AddSingleton(navigation)
            .AddSingleton(urls).AddSingleton(ContentService(PublishedNode()))
            .AddSingleton(Substitute.For<IHttpClientFactory>()).AddSingleton<Crawler>();
        return Create(_ => Response(""), services, page);
    }
}
