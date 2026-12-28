using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Performance;

/// <summary>Registers performance checks.</summary>
public static class PerformanceChecksRegistration
{
    /// <summary>Adds all twelve checks with transient lifetimes.</summary>
    public static IServiceCollection AddPerformanceChecks(this IServiceCollection s)
    {
        s.AddTransient<IAuditCheck, LcpCheck>();
        s.AddTransient<IAuditCheck, InpCheck>();
        s.AddTransient<IAuditCheck, ClsCheck>();
        s.AddTransient<IAuditCheck, FcpCheck>();
        s.AddTransient<IAuditCheck, TtfbCheck>();
        s.AddTransient<IAuditCheck, ImagesOversizedCheck>();
        s.AddTransient<IAuditCheck, ImagesDimensionsCheck>();
        s.AddTransient<IAuditCheck, ImagesLazyCheck>();
        s.AddTransient<IAuditCheck, JsBlockingCheck>();
        s.AddTransient<IAuditCheck, CssBlockingCheck>();
        s.AddTransient<IAuditCheck, NoJsContentAccessibleCheck>();
        s.AddTransient<IAuditCheck, DomSizeCheck>();
        return s;
    }
}
