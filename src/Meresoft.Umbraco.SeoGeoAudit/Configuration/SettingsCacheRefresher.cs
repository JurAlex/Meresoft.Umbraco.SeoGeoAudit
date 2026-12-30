using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Cache;

namespace Meresoft.Umbraco.SeoGeoAudit.Configuration;

/// <summary>Reloads saved settings, field mappings and profiles on every server after a change on one of them.</summary>
public sealed class SettingsCacheRefresher(IServiceScopeFactory scopes, AuditDatabase database,
    ILogger<SettingsCacheRefresher> logger) : ICacheRefresher
{
    /// <summary>Identifies the refresher in the messages between servers.</summary>
    public static readonly Guid Id = new("7d0b6a52-6a0e-4b0f-9d53-3f4c1f1e8a27");

    public Guid RefresherUniqueId => Id;
    public string Name => "SEO GEO Audit settings";

    public void RefreshAll()
    {
        // A server that has not applied the migrations yet reads the settings at the end of its startup.
        if (!database.Ready) return;
        try
        {
            Task.Run(async () =>
            {
                await using var scope = scopes.CreateAsyncScope();
                await LoadAsync(scope.ServiceProvider, CancellationToken.None);
            }).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            // Umbraco processes messages of all caches together, so this one must not stop the others.
            logger.LogError(ex, "SEO/GEO settings changed on another server could not be loaded. The previous settings stay in use");
        }
    }

    public void Refresh(int id) => RefreshAll();
    public void Refresh(Guid id) => RefreshAll();
    public void Remove(int id) => RefreshAll();

    internal static async Task LoadAsync(IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<AuditDbContext>();
        await services.GetRequiredService<SettingsOverrides>().LoadAsync(db, ct);
        await services.GetRequiredService<FieldOverrides>().LoadAsync(db, ct);
        await services.GetRequiredService<DocumentProfiles>().LoadAsync(db, ct);
    }
}
