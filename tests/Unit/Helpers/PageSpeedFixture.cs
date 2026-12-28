using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Meresoft.Umbraco.SeoGeoAudit.Tests.Helpers;

internal static class PageSpeedFixture
{
    internal static readonly PsiResult Limits = new(2.5m, 200m, 0.1m, 1.8m, 0.8m, false, null);

    internal static AuditContext PageSpeed(PsiResult? desktop, PsiResult? mobile = null)
    {
        var client = Substitute.For<IPageSpeedInsightsClient>();
        client.GetAsync(AuditContextBuilder.PageUrl, "desktop", Arg.Any<CancellationToken>())
            .Returns(desktop is null
                ? Task.FromException<PsiResult>(new HttpRequestException("PageSpeed request failed"))
                : Task.FromResult(desktop));
        client.GetAsync(AuditContextBuilder.PageUrl, "mobile", Arg.Any<CancellationToken>())
            .Returns(mobile ?? PsiResult.Empty);
        return AuditContextBuilder.Create(_ => AuditContextBuilder.Response(""),
            new ServiceCollection().AddSingleton(client));
    }
}
