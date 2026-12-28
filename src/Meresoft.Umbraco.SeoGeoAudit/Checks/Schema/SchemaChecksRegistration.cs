using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Schema;

/// <summary>Registers structured data checks.</summary>
public static class SchemaChecksRegistration
{
    /// <summary>Adds all schema checks as transient services.</summary>
    public static IServiceCollection AddSchemaChecks(this IServiceCollection s)
    {
        s.AddTransient<IAuditCheck, OrganizationCheck>();
        s.AddTransient<IAuditCheck, WebsiteCheck>();
        s.AddTransient<IAuditCheck, BreadcrumblistCheck>();
        s.AddTransient<IAuditCheck, ArticleCheck>();
        s.AddTransient<IAuditCheck, ProductCheck>();
        s.AddTransient<IAuditCheck, FaqpageCheck>();
        s.AddTransient<IAuditCheck, ReviewCheck>();
        s.AddTransient<IAuditCheck, LocalbusinessCheck>();
        s.AddTransient<IAuditCheck, ValidationRequiredFieldsCheck>();
        s.AddTransient<IAuditCheck, ValidationEmptyFieldsCheck>();
        s.AddTransient<IAuditCheck, JsonldFormatCheck>();
        s.AddTransient<IAuditCheck, GenerationFromPropertiesCheck>();
        s.AddTransient<IAuditCheck, SameasCheck>();
        return s;
    }
}
