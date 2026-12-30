using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;

namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice;

/// <summary>Protects private responses, including early authorization and validation failures.</summary>
internal sealed class PrivateAuditResponses : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(async (context, proceed) =>
        {
            var path = context.Request.Path;
            if (path.StartsWithSegments("/umbraco/management/api/v1/seogeoaudit") ||
                path.StartsWithSegments("/umbraco/backoffice/seogeoaudit"))
                context.Response.OnStarting(() =>
                {
                    context.Response.Headers.CacheControl = "private, no-store";
                    return Task.CompletedTask;
                });
            await proceed();
        });
        next(app);
    };
}
