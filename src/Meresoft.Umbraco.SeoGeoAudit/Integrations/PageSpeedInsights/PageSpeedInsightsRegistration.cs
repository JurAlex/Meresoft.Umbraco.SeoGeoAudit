using Meresoft.Umbraco.SeoGeoAudit.Security;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;
using Microsoft.Extensions.DependencyInjection;

namespace Meresoft.Umbraco.SeoGeoAudit.Integrations.PageSpeedInsights;

/// <summary>Registers the PageSpeed Insights client and its cache.</summary>
public static class PageSpeedInsightsRegistration
{
    /// <summary>Adds the client used by the performance checks.</summary>
    public static IServiceCollection AddPageSpeedInsights(this IServiceCollection services)
    {
        services.AddMemoryCache();
        services.AddHttpClient(PageSpeedInsightsClient.ClientName).SecureTransport();
        services.AddSingleton<IPageSpeedInsightsClient, PageSpeedInsightsClient>();
        return services;
    }
}
