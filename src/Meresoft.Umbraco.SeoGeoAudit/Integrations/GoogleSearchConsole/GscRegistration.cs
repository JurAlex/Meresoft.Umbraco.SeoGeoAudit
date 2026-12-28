using Meresoft.Umbraco.SeoGeoAudit.Integrations.BusinessProfile;
using Meresoft.Umbraco.SeoGeoAudit.Security;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;
using Microsoft.Extensions.DependencyInjection;

namespace Meresoft.Umbraco.SeoGeoAudit.Integrations.GoogleSearchConsole;

/// <summary>Registers Search Console and its GEO reporting adapter.</summary>
public static class GscRegistration
{
    public static IServiceCollection AddGoogleSearchConsole(this IServiceCollection services)
    {
        services.AddDataProtection();
        services.AddHttpClient(nameof(BusinessProfileClient)).SecureTransport();
        services.AddScoped<BusinessProfileClient>();
        services.AddScoped<IGeoBusinessProfile>(sp => sp.GetRequiredService<BusinessProfileClient>());
        services.AddHttpClient(nameof(GoogleSearchConsoleClient)).SecureTransport();
        services.AddSingleton<IGscIntegration, GscIntegration>();
        services.AddSingleton<GoogleSearchConsoleClient>();
        services.AddSingleton<IGeoSearchReport>(sp => (GscIntegration)sp.GetRequiredService<IGscIntegration>());
        services.AddControllers().AddApplicationPart(typeof(GscOAuthController).Assembly);
        return services;
    }
}
