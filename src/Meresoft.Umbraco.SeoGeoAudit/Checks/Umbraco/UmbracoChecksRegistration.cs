using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Umbraco;

/// <summary>Registers the Umbraco audit checks.</summary>
public static class UmbracoChecksRegistration
{
    /// <summary>Adds all eight checks with transient lifetimes.</summary>
    public static IServiceCollection AddUmbracoChecks(this IServiceCollection s)
    {
        s.AddTransient<IAuditCheck, DoctypeNoTemplateCheck>();
        s.AddTransient<IAuditCheck, MediaUnusedCheck>();
        s.AddTransient<IAuditCheck, MediaAltMissingCheck>();
        s.AddTransient<IAuditCheck, ContentSeoFieldsEmptyCheck>();
        s.AddTransient<IAuditCheck, TemplatesMasterSeoBlocksCheck>();
        s.AddTransient<IAuditCheck, CulturesDomainsMapCheck>();
        s.AddTransient<IAuditCheck, ExcludePathsAppliedCheck>();
        s.AddTransient<IAuditCheck, PublishedStateConsistencyCheck>();
        return s;
    }
}
