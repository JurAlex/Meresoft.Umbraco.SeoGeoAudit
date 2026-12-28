using Umbraco.Cms.Infrastructure.Migrations;

namespace Meresoft.Umbraco.SeoGeoAudit.Data.Migrations;

/// <summary>Retains the original content tree for access checks on grouped reports.</summary>
public sealed class SourceRoots(IMigrationContext context) : AsyncMigrationBase(context)
{
    protected override Task MigrateAsync()
    {
        Execute.Sql("ALTER TABLE SeoGeoAuditResultScopes ADD SourceRootId int NULL;").Do();
        return Task.CompletedTask;
    }
}
