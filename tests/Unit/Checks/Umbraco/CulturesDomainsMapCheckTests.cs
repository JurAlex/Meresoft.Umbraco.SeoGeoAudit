using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.UmbracoFixture;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Umbraco;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Umbraco;

public sealed class CulturesDomainsMapCheckTests() : AuditCheckTestBase(new CulturesDomainsMapCheck())
{
    protected override AuditContext Passing() => Domains("en-US", "fr-FR");

    protected override AuditContext Failing() => Domains("en-US");

    protected override AuditContext Error() => Site(new ServiceCollection());

    private static AuditContext Domains(params string[] cultures)
    {
        var domains = cultures.Select(culture =>
        {
            var domain = Substitute.For<IDomain>();
            domain.RootContentId.Returns(1);
            domain.LanguageIsoCode.Returns(culture);
            return domain;
        }).ToArray();
        var service = Substitute.For<IDomainService>();
        service.GetAllAsync(true).Returns(domains.AsEnumerable());
        return Site(new ServiceCollection().AddSingleton(service));
    }
}
