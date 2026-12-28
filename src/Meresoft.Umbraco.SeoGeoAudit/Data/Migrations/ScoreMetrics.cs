using Umbraco.Cms.Infrastructure.Migrations;

namespace Meresoft.Umbraco.SeoGeoAudit.Data.Migrations;

/// <summary>Leaves earlier runs unchanged. A null metrics column identifies the original formula.</summary>
public sealed class ScoreMetrics(IMigrationContext context) : AsyncMigrationBase(context)
{
    protected override Task MigrateAsync()
    {
        Execute.Sql("ALTER TABLE SeoGeoAuditRuns ADD ScoreMetricsJson nvarchar(max) NULL;").Do();
        return Task.CompletedTask;
    }
}
