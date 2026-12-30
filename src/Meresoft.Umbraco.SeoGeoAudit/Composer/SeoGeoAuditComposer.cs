using Meresoft.Umbraco.SeoGeoAudit.Security;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Checks;
using Meresoft.Umbraco.SeoGeoAudit.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Data.Migrations;
using Meresoft.Umbraco.SeoGeoAudit.Data.Repositories;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Meresoft.Umbraco.SeoGeoAudit.Integrations.GoogleSearchConsole;
using Meresoft.Umbraco.SeoGeoAudit.Integrations.PageSpeedInsights;
using Meresoft.Umbraco.SeoGeoAudit.Reporting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Hosting;
using Umbraco.Cms.Core.Migrations;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Scoping;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Infrastructure.Migrations;
using Umbraco.Cms.Infrastructure.Migrations.Upgrade;
using Umbraco.Extensions;

namespace Meresoft.Umbraco.SeoGeoAudit.Composer;

/// <summary>Registers the audit plugin with the Umbraco application.</summary>
public sealed class SeoGeoAuditComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        var services = builder.Services;
        services.Configure<SiteDiscoveryOptions>(builder.Config.GetSection("Meresoft:SeoGeoAudit:SiteDiscovery"));
        services.Configure<SeoGeoAuditOptions>(builder.Config.GetSection("Meresoft:SeoGeoAudit"));
        services.AddSingleton<IValidateOptions<SeoGeoAuditOptions>, SeoGeoAuditOptionsValidator>();
        services.AddSeoGeoAuditChecks();

        services.AddSingleton<AuditDatabase>();
        services.AddDbContext<AuditDbContext>((sp, o) => o.UseSqlServer(sp.GetRequiredService<AuditDatabase>().ConnectionString));
        services.AddScoped<IAuditRunRepository, AuditRunRepository>();
        services.AddScoped<ICheckResultRepository, CheckResultRepository>();
        services.AddScoped<ISnapshotRepository, SnapshotRepository>();
        services.AddScoped<AuditCheckRegistry>();
        services.AddScoped<IAuditCheckRegistry>(sp => sp.GetRequiredService<AuditCheckRegistry>());
        services.AddScoped<RunState>();
        services.AddScoped<ILeaseStore>(sp => new LeaseStore(
            sp.GetRequiredService<AuditDatabase>().ConnectionString!, sp.GetRequiredService<TimeProvider>()));
        services.AddHttpContextAccessor();
        services.AddScoped<AuditRunner>();
        services.AddScoped<Crawler>();
        services.AddScoped<ReportingService>();
        services.AddScoped<IReportingService>(sp => sp.GetRequiredService<ReportingService>());
        services.AddScoped<SeoGeoAuditService>();
        services.AddScoped<ISeoGeoAuditService>(sp => sp.GetRequiredService<SeoGeoAuditService>());
        services.Configure<PropertyMappingOptions>(builder.Config.GetSection("Meresoft:SeoGeoAudit:PropertyMapping"));
        services.AddSingleton<IValidateOptions<ProfileOptions>, ProfileOptionsValidator>();
        services.AddOptions<ProfileOptions>().Bind(builder.Config.GetSection("Meresoft:SeoGeoAudit:Profiles")).ValidateOnStart();
        services.AddSingleton<DocumentProfiles>();
        services.AddSingleton(TimeProvider.System);
        Diagnostics.AuditHealthCheck.Register(services, builder.Config);
        services.AddSingleton<RunActivity>();
        services.AddScoped<AuditRecoveryService>();
        services.AddScoped<AuditRetentionService>();
        services.AddHostedService<AuditMaintenance>();
        services.AddSingleton<AuditScheduler>();
        services.AddHostedService(sp => sp.GetRequiredService<AuditScheduler>());

        services.Configure<ExternalServicesOptions>(builder.Config.GetSection("Meresoft:SeoGeoAudit:ExternalServices"));
        services.AddGoogleSearchConsole();
        services.AddPageSpeedInsights();
        services.AddSingleton<SiteRunGate>();
        services.AddHttpClient("SeoGeoAudit", (sp, client) =>
        {
            if (Uri.TryCreate(sp.GetRequiredService<IHostingEnvironment>().ApplicationMainUrl?.ToString(),
                UriKind.Absolute, out var site))
                client.BaseAddress = site;
        }).SecureTransport();
        services.AddMemoryCache();
        builder.AddNotificationAsyncHandler<UmbracoApplicationStartingNotification, AuditMigrationHandler>();
    }
}

/// <summary>Applies the plugin migrations once Umbraco has a running database.</summary>
public sealed class AuditMigrationHandler(IRuntimeState runtime, IMigrationPlanExecutor executor,
    ICoreScopeProvider scopes, IKeyValueService keys, AuditDatabase database, ILogger<AuditMigrationHandler> logger) : INotificationAsyncHandler<UmbracoApplicationStartingNotification>
{
    internal static MigrationPlan Plan()
    {
        var plan = new MigrationPlan("Meresoft.SeoGeoAudit");
        // The first step stays ahead of InitialCreate: installations that already have the tables never run it.
        plan.From(string.Empty).To<GrantAdministratorsAccess>("Meresoft.SeoGeoAudit.AdministratorsAccess")
            .To<InitialCreate>("Meresoft.SeoGeoAudit.InitialCreate")
            .To<ResultScopes>("Meresoft.SeoGeoAudit.ResultScopes")
            .To<ScoreMetrics>("Meresoft.SeoGeoAudit.ScoreMetrics")
            .To<AuditLifecycle>("Meresoft.SeoGeoAudit.AuditLifecycle")
            .To<AuditProgressColumns>("Meresoft.SeoGeoAudit.AuditProgressColumns")
            .To<SourceRoots>("Meresoft.SeoGeoAudit.SourceRoots")
            .To<SiteAuditReports>("Meresoft.SeoGeoAudit.SiteAuditReports")
            .To<ResultProfiles>("Meresoft.SeoGeoAudit.ResultProfiles")
            .To<ResultTemplates>("Meresoft.SeoGeoAudit.ResultTemplates")
            .To<IgnoreRules>("Meresoft.SeoGeoAudit.IgnoreRules")
            .To<IgnoreRuleHistory>("Meresoft.SeoGeoAudit.IgnoreRuleHistory");
        return plan;
    }

    public async Task HandleAsync(UmbracoApplicationStartingNotification notification, CancellationToken cancellationToken)
    {
        if (runtime.Level != RuntimeLevel.Run) return;
        if (!database.Supported)
        {
            logger.LogWarning(AuditDatabase.UnsupportedReason);
            return;
        }
        cancellationToken.ThrowIfCancellationRequested();
        await new Upgrader(Plan()).ExecuteAsync(executor, scopes, keys);
        database.Ready = true;
    }
}
