using Umbraco.Cms.Infrastructure.Migrations;

namespace Meresoft.Umbraco.SeoGeoAudit.Data.Migrations;

/// <summary>Records the document profile each page result was produced with.</summary>
public sealed class ResultProfiles(IMigrationContext context) : AsyncMigrationBase(context)
{
    protected override Task MigrateAsync()
    {
        Execute.Sql("ALTER TABLE SeoGeoAuditResultScopes ADD Profile nvarchar(50) NULL;").Do();
        return Task.CompletedTask;
    }
}
