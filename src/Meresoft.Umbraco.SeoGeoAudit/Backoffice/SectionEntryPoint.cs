using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Manifest;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Infrastructure.Manifest;
using Umbraco.Extensions;

namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice;

/// <summary>Composes the backoffice section, policies and settings for Umbraco 17.</summary>
public sealed class SectionEntryPoint : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        if (!Composer.AuditDatabase.Supported(builder.Config)) return;
        var services = builder.Services;
        services.AddSingleton<IPackageManifestReader, AuditManifestReader>();
        services.AddSingleton<FieldOverrides>();
        services.AddSingleton<IOptions<Configuration.PropertyMappingOptions>>(sp => sp.GetRequiredService<FieldOverrides>());
        services.AddSingleton<SettingsOverrides>();
        services.AddSingleton<IPostConfigureOptions<SeoGeoAuditOptions>>(sp => sp.GetRequiredService<SettingsOverrides>());
        services.AddSingleton<IOptions<SeoGeoAuditOptions>, CurrentAuditOptions>();
        builder.AddNotificationAsyncHandler<UmbracoApplicationStartedNotification, SettingsStartup>();
        AddPolicies(services);
    }

    internal static void AddPolicies(IServiceCollection services)
    {
        services.AddTransient<Microsoft.AspNetCore.Hosting.IStartupFilter, PrivateAuditResponses>();
        services.AddSingleton<Engine.ActiveAudits>();
        services.AddAuthorization(options =>
        {
            string[] permissions =
            [
                SeoGeoAuditPermissions.Read, SeoGeoAuditPermissions.Run, SeoGeoAuditPermissions.Settings,
                SeoGeoAuditPermissions.Export, SeoGeoAuditPermissions.Integrations
            ];
            foreach (var permission in permissions)
            {
                if (options.GetPolicy(permission) is not null) continue;
                options.AddPolicy(permission, policy => policy.RequireAuthenticatedUser().RequireAssertion(ctx =>
                    ctx.User.IsInRole("admin") || ctx.User.HasClaim("permission", permission)));
            }
        });
    }
}

// Consumers that read IOptions.Value per operation should see the latest saved settings too.
internal sealed class CurrentAuditOptions(IOptionsMonitor<SeoGeoAuditOptions> monitor) : IOptions<SeoGeoAuditOptions>
{
    public SeoGeoAuditOptions Value => monitor.CurrentValue;
}

/// <summary>Supplies the private manifest through the Umbraco 17 manifest reader API.</summary>
public sealed class AuditManifestReader(IHostApplicationLifetime lifetime) : IPackageManifestReader
{
    public async Task<IEnumerable<PackageManifest>> ReadPackageManifestsAsync()
    {
        await using var stream = typeof(AuditManifestReader).Assembly
            .GetManifestResourceStream("Meresoft.SeoGeoAudit.manifest.json")
            ?? throw new InvalidOperationException("Missing embedded SEO GEO Audit manifest.");
        var manifest = await JsonSerializer.DeserializeAsync<PackageManifest>(stream,
            JsonSerializerOptions.Web, lifetime.ApplicationStopping);
        return [manifest ?? throw new InvalidDataException("Empty SEO GEO Audit manifest.")];
    }
}
