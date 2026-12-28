using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Umbraco.Cms.Core.PublishedCache;
using Xunit;
using static Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers.AuditContextBuilder;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Checks.OnPage;

public sealed class LangAttributeCheckTests() : AuditCheckTestBase(new LangAttributeCheck())
{
    [Theory]
    [InlineData("", "en-US", "en", AuditStatus.Passed)]
    [InlineData(" ", "fr-CA", "fr-FR", AuditStatus.Passed)]
    [InlineData("", "fr-CA", "en", AuditStatus.Failed)]
    [InlineData("de-DE", "en-US", "en", AuditStatus.Failed)]
    [InlineData("", "en-US", "", AuditStatus.Failed)]
    [InlineData("", "", "en", AuditStatus.Skipped)]
    public async Task LanguageUsesPageThenDefault(string culture, string site, string lang, AuditStatus expected)
    {
        var accessor = Substitute.For<IDefaultCultureAccessor>();
        accessor.DefaultCulture.Returns(site);
        using var services = new ServiceCollection().AddSingleton(accessor).BuildServiceProvider();
        var source = WithHtml($"<html lang='{lang}'>");
        using var http = source.Http;
        var ctx = new AuditContext
        {
            Culture = culture, Services = services, Http = http, Url = source.Url,
            SiteDomain = source.SiteDomain, Thresholds = source.Thresholds
        };
        var result = await new LangAttributeCheck().ExecuteAsync(ctx, default);
        Assert.Equal(expected, result.Status);
    }

    protected override AuditContext Passing() => WithHtml("<html lang=en-GB>");

    protected override AuditContext Failing() => WithHtml("<html lang=fr>");
}
