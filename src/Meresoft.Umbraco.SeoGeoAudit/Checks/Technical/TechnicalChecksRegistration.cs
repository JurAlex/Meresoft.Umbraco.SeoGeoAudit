using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Registers independent technical audit checks.</summary>
public static class TechnicalChecksRegistration
{
    /// <summary>Adds all technical checks with transient lifetimes.</summary>
    public static IServiceCollection AddTechnicalChecks(this IServiceCollection s)
    {
        s.AddTransient<IAuditCheck, RobotsExistsCheck>();
        s.AddTransient<IAuditCheck, RobotsValidCheck>();
        s.AddTransient<IAuditCheck, RobotsSitemapLinkCheck>();
        s.AddTransient<IAuditCheck, SitemapExistsCheck>();
        s.AddTransient<IAuditCheck, SitemapValidCheck>();
        s.AddTransient<IAuditCheck, SitemapConsistencyCheck>();
        s.AddTransient<IAuditCheck, SitemapIndexBloatCheck>();
        s.AddTransient<IAuditCheck, HttpPageStatusCheck>();
        s.AddTransient<IAuditCheck, HttpStatus4xxCheck>();
        s.AddTransient<IAuditCheck, HttpStatus5xxCheck>();
        s.AddTransient<IAuditCheck, HttpRedirectChainCheck>();
        s.AddTransient<IAuditCheck, CanonicalSelfCheck>();
        s.AddTransient<IAuditCheck, CanonicalTargetCheck>();
        s.AddTransient<IAuditCheck, CanonicalConflictCheck>();
        s.AddTransient<IAuditCheck, MetaRobotsNoindexCheck>();
        s.AddTransient<IAuditCheck, MetaRobotsFollowCheck>();
        s.AddTransient<IAuditCheck, HttpsFinalCheck>();
        s.AddTransient<IAuditCheck, HttpsMixedContentCheck>();
        s.AddTransient<IAuditCheck, DomainsMultisiteCheck>();
        s.AddTransient<IAuditCheck, HreflangPresentCheck>();
        s.AddTransient<IAuditCheck, HreflangReciprocalCheck>();
        s.AddTransient<IAuditCheck, SoftNotFoundCheck>();
        s.AddTransient<IAuditCheck, HostVariantCheck>();
        s.AddTransient<IAuditCheck, TrailingSlashCheck>();
        s.AddTransient<IAuditCheck, OrphanPagesCheck>();
        s.AddTransient<IAuditCheck, PageDepthCheck>();
        s.AddTransient<IAuditCheck, SingleLinkCheck>();
        return s;
    }
}
