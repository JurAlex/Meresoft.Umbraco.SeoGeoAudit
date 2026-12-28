using Umbraco.Cms.Infrastructure.Migrations;

namespace Meresoft.Umbraco.SeoGeoAudit.Data.Migrations;

/// <summary>Preserves the root and language of each page finding without rewriting earlier runs.</summary>
public sealed class ResultScopes(IMigrationContext ctx) : AsyncMigrationBase(ctx)
{
    protected override Task MigrateAsync()
    {
        Execute.Sql("""
            CREATE TABLE SeoGeoAuditResultScopes (
                ResultId uniqueidentifier PRIMARY KEY REFERENCES SeoGeoAuditRunCheckResults(Id) ON DELETE CASCADE,
                RunId uniqueidentifier NOT NULL,
                SiteId int NOT NULL,
                Culture nvarchar(20) NOT NULL
            );
            CREATE INDEX IX_AuditScopes_Run_Site ON SeoGeoAuditResultScopes(RunId,SiteId,Culture);
            """).Do();
        return Task.CompletedTask;
    }
}
