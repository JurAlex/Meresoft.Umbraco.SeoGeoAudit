using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Umbraco.Cms.Core.Models;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.UmbracoFixture;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Umbraco;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.Umbraco;

public sealed class MediaAltMissingCheckTests() : AuditCheckTestBase(new MediaAltMissingCheck())
{
    protected override AuditContext Passing() => Photo("Coastal trail");

    protected override AuditContext Failing() => Photo("  ");

    protected override AuditContext Error() => Site(new ServiceCollection());

    private static AuditContext Photo(string alt)
    {
        var image = Image(10);
        var properties = new PropertyCollection([Property("umbracoAltText", alt)]);
        image.Properties.Returns(properties);
        return Site(new ServiceCollection().AddSingleton(MediaService(image)));
    }
}
