using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Content;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Umbraco;
using Microsoft.Extensions.DependencyInjection;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks;

/// <summary>Registers all seven audit categories.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Adds all SEO and GEO checks to the service collection.</summary>
    public static IServiceCollection AddSeoGeoAuditChecks(this IServiceCollection s)
    {
        s.AddTechnicalChecks();
        s.AddOnPageChecks();
        s.AddContentChecks();
        s.AddSchemaChecks();
        s.AddPerformanceChecks();
        s.AddGeoChecks();
        s.AddUmbracoChecks();
        return s;
    }
}
