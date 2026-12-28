using Umbraco.Cms.Infrastructure.Migrations;

namespace Meresoft.Umbraco.SeoGeoAudit.Data.Migrations;

/// <summary>Adds snapshot identity, run activity and a shared scheduler lease without rewriting legacy reports.</summary>
public sealed class AuditLifecycle(IMigrationContext context) : AsyncMigrationBase(context)
{
    protected override Task MigrateAsync()
    {
        Execute.Sql("""
            ALTER TABLE SeoGeoAuditRuns ADD LastActivityUtc datetime2 NULL;
            ALTER TABLE SeoGeoAuditSnapshots ADD RunId uniqueidentifier NULL, Culture nvarchar(20) NULL, ScoreVersion int NULL;
            CREATE TABLE SeoGeoAuditLeases (
                Name nvarchar(100) PRIMARY KEY, OwnerId uniqueidentifier NULL,
                ExpiresUtc datetime2 NOT NULL, OccurrenceUtc datetime2 NULL
            );
            INSERT INTO SeoGeoAuditLeases(Name,ExpiresUtc) VALUES ('scheduler','19000101');
            CREATE INDEX IX_AuditFixLogs_Result ON SeoGeoAuditFixLogs(CheckResultId);
            """).Do();
        Execute.Sql("""
            CREATE UNIQUE INDEX IX_AuditSnapshot_Identity
                ON SeoGeoAuditSnapshots(RunId,SiteId,Culture,ScoreVersion) WHERE RunId IS NOT NULL;
            CREATE INDEX IX_AuditActivity ON SeoGeoAuditRuns(Status,LastActivityUtc);
            """).Do();
        return Task.CompletedTask;
    }
}
