using Umbraco.Cms.Infrastructure.Migrations;

namespace Meresoft.Umbraco.SeoGeoAudit.Data.Migrations;

/// <summary>Distinguishes site audits from page runs and records verified field mappings.</summary>
public sealed class SiteAuditReports(IMigrationContext context) : AsyncMigrationBase(context)
{
    protected override Task MigrateAsync()
    {
        Execute.Sql("""
            ALTER TABLE SeoGeoAuditRuns ADD IsSiteAudit bit NULL;
            ALTER TABLE SeoGeoAuditResultScopes ADD EditorField nvarchar(255) NULL;
            """).Do();
        return Task.CompletedTask;
    }
}
