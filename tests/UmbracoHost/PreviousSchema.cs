using Meresoft.Umbraco.SeoGeoAudit.Data.Migrations;
using Microsoft.Data.SqlClient;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Migrations;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Scoping;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Infrastructure.Migrations;
using Umbraco.Cms.Infrastructure.Migrations.Upgrade;

internal sealed class PreviousSchema(IRuntimeState runtime, IMigrationPlanExecutor executor,
    ICoreScopeProvider scopes, IKeyValueService keys, IConfiguration configuration)
    : INotificationAsyncHandler<UmbracoApplicationStartingNotification>
{
    public async Task HandleAsync(UmbracoApplicationStartingNotification notification, CancellationToken ct)
    {
        if (runtime.Level != RuntimeLevel.Run) return;
        var plan = new MigrationPlan("Meresoft.SeoGeoAudit");
        plan.From(string.Empty).To<InitialCreate>("Meresoft.SeoGeoAudit.InitialCreate");
        await new Upgrader(plan).ExecuteAsync(executor, scopes, keys);
        await using var db = new SqlConnection(configuration.GetConnectionString("umbracoDbDSN"));
        await db.OpenAsync(ct);
        await using var command = new SqlCommand("""
            IF OBJECT_ID('SeoGeoAuditResultScopes') IS NOT NULL THROW 50000, 'Expected previous schema', 1;
            INSERT INTO SeoGeoAuditRuns (Id,StartedAtUtc,Status,[Trigger],TotalChecks,PassedChecks,FailedChecks,HealthScore,ErrorMessage)
            VALUES ('12345678-0000-0000-0000-000000000001',SYSUTCDATETIME(),1,0,1,1,0,100,'before upgrade');
            """, db);
        await command.ExecuteNonQueryAsync(ct);
    }
}
