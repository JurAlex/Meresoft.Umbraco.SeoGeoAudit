using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Technical;

public sealed class DomainsMultisiteCheckTests() : AuditCheckTestBase(new DomainsMultisiteCheck())
{
    protected override AuditContext Passing() => Site("en-US", "fr-FR");

    protected override AuditContext Failing() => Site("en-US");

    protected override AuditContext Error() => Multilingual("");

    private static AuditContext Site(params string[] cultures)
    {
        var domains = cultures.Select(culture =>
        {
            var domain = Substitute.For<IDomain>();
            domain.RootContentId.Returns(1);
            domain.LanguageIsoCode.Returns(culture);
            return domain;
        }).ToArray();
        var service = Substitute.For<IDomainService>();
        service.GetAllAsync(false).Returns(domains.AsEnumerable());
        return Multilingual("", new ServiceCollection().AddSingleton(service));
    }
}
