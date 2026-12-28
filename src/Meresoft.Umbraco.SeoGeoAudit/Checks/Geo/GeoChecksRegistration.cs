using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Geo;

/// <summary>Registers GEO checks.</summary>
public static class GeoChecksRegistration
{
    /// <summary>Adds all nine checks with transient lifetimes.</summary>
    public static IServiceCollection AddGeoChecks(this IServiceCollection s)
    {
        s.AddTransient<IAuditCheck, LlmsTxtExistsCheck>();
        s.AddTransient<IAuditCheck, LlmsTxtValidCheck>();
        s.AddTransient<IAuditCheck, AiCrawlersAllowedCheck>();
        s.AddTransient<IAuditCheck, AiVisibilityGscCheck>();
        s.AddTransient<IAuditCheck, EntityLinkingCheck>();
        s.AddTransient<IAuditCheck, TopicDepthCheck>();
        s.AddTransient<IAuditCheck, NapGbpCheck>();
        s.AddTransient<IAuditCheck, QuotesDataBackedCheck>();
        s.AddTransient<IAuditCheck, StructuredSummaryCheck>();
        return s;
    }
}
