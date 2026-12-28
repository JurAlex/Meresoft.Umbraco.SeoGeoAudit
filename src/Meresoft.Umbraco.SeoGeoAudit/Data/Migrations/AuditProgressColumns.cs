using Umbraco.Cms.Infrastructure.Migrations;

namespace Meresoft.Umbraco.SeoGeoAudit.Data.Migrations;

/// <summary>Persists page counters and the initiating backoffice user for API runs.</summary>
public sealed class AuditProgressColumns(IMigrationContext context) : AsyncMigrationBase(context)
{
    protected override Task MigrateAsync()
    {
        Execute.Sql("""
            ALTER TABLE SeoGeoAuditRuns ADD OwnerUserId int NULL, PlannedPages int NULL, ProcessedPages int NULL;
            """).Do();
        return Task.CompletedTask;
    }
}
