using Umbraco.Cms.Infrastructure.Migrations;

namespace Meresoft.Umbraco.SeoGeoAudit.Data.Migrations;

/// <summary>Retains accepted findings after a user restores them.</summary>
public sealed class IgnoreRuleHistory(IMigrationContext context) : AsyncMigrationBase(context)
{
    protected override Task MigrateAsync()
    {
        Execute.Sql("ALTER TABLE SeoGeoAuditIgnoreRules ADD RestoredAtUtc datetime2 NULL, RestoredByUserId int NULL;").Do();
        return Task.CompletedTask;
    }
}
