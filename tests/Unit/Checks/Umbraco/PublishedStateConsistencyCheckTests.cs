using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.UmbracoFixture;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Umbraco;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Umbraco;

public sealed class PublishedStateConsistencyCheckTests() : AuditCheckTestBase(new PublishedStateConsistencyCheck())
{
    protected override AuditContext Passing() => Variants("en-US", "fr-FR");

    protected override AuditContext Failing() => Variants("en-US");

    protected override AuditContext Error() => Site(new ServiceCollection());

    private static AuditContext Variants(params string[] published)
    {
        var languages = new[] { "en-US", "fr-FR" }.Select(code =>
        {
            var language = Substitute.For<ILanguage>();
            language.IsoCode.Returns(code);
            return language;
        }).ToArray();
        var service = Substitute.For<ILanguageService>();
        service.GetAllAsync().Returns(languages.AsEnumerable());
        var node = PublishedNode();
        node.ContentType.Variations.Returns(ContentVariation.Culture);
        node.PublishedCultures.Returns(published);
        return Site(new ServiceCollection().AddSingleton(service).AddSingleton(ContentService(node)));
    }
}
