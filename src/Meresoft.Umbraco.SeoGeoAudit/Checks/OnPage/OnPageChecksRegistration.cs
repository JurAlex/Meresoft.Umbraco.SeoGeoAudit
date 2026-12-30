using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Registers on-page audit checks.</summary>
public static class OnPageChecksRegistration
{
    /// <summary>Adds all on-page checks as transient services.</summary>
    public static IServiceCollection AddOnPageChecks(this IServiceCollection s)
    {
        s.AddTransient<IAuditCheck, TitleExistsCheck>();
        s.AddTransient<IAuditCheck, TitleLengthCheck>();
        s.AddTransient<IAuditCheck, TitleUniqueCheck>();
        s.AddTransient<IAuditCheck, TitleKeywordPositionCheck>();
        s.AddTransient<IAuditCheck, DescriptionExistsCheck>();
        s.AddTransient<IAuditCheck, DescriptionLengthCheck>();
        s.AddTransient<IAuditCheck, DescriptionUniqueCheck>();
        s.AddTransient<IAuditCheck, H1ExistsCheck>();
        s.AddTransient<IAuditCheck, H1UniqueCheck>();
        s.AddTransient<IAuditCheck, HeadingsHierarchyCheck>();
        s.AddTransient<IAuditCheck, HeadingsEmptyCheck>();
        s.AddTransient<IAuditCheck, LinksInternalCountCheck>();
        s.AddTransient<IAuditCheck, LinksBrokenInternalCheck>();
        s.AddTransient<IAuditCheck, LinksBrokenExternalCheck>();
        s.AddTransient<IAuditCheck, LinksAnchorsCheck>();
        s.AddTransient<IAuditCheck, LinksNofollowInternalCheck>();
        s.AddTransient<IAuditCheck, ImagesAltMissingCheck>();
        s.AddTransient<IAuditCheck, ImagesAltEmptyCheck>();
        s.AddTransient<IAuditCheck, OgTagsCheck>();
        s.AddTransient<IAuditCheck, OgImageCheck>();
        s.AddTransient<IAuditCheck, TwitterTagsCheck>();
        s.AddTransient<IAuditCheck, BreadcrumbsCheck>();
        s.AddTransient<IAuditCheck, LangAttributeCheck>();
        s.AddTransient<IAuditCheck, ViewportCheck>();
        s.AddTransient<IAuditCheck, CharsetCheck>();
        return s;
    }
}
