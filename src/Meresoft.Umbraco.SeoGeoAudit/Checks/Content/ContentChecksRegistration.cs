using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Content;

/// <summary>Registers content audit checks.</summary>
public static class ContentChecksRegistration
{
    /// <summary>Adds all content checks as transient services.</summary>
    public static IServiceCollection AddContentChecks(this IServiceCollection s)
    {
        s.AddTransient<IAuditCheck, ThinCheck>();
        s.AddTransient<IAuditCheck, DuplicateCheck>();
        s.AddTransient<IAuditCheck, FreshnessCheck>();
        s.AddTransient<IAuditCheck, AuthorPresentCheck>();
        s.AddTransient<IAuditCheck, AuthorSchemaCheck>();
        s.AddTransient<IAuditCheck, PublishedDateCheck>();
        s.AddTransient<IAuditCheck, UpdatedDateCheck>();
        s.AddTransient<IAuditCheck, FaqBlockCheck>();
        s.AddTransient<IAuditCheck, QuestionHeadingsCheck>();
        s.AddTransient<IAuditCheck, FrontLoadingCheck>();
        s.AddTransient<IAuditCheck, ChunkabilityCheck>();
        s.AddTransient<IAuditCheck, CitationsCheck>();
        s.AddTransient<IAuditCheck, NapConsistencyCheck>();
        return s;
    }
}
