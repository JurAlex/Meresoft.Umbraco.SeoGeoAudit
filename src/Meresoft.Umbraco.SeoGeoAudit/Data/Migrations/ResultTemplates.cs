using Umbraco.Cms.Infrastructure.Migrations;

namespace Meresoft.Umbraco.SeoGeoAudit.Data.Migrations;

/// <summary>Records the document type and template of each page result, so that problems can be traced to a template.</summary>
public sealed class ResultTemplates(IMigrationContext context) : AsyncMigrationBase(context)
{
    protected override Task MigrateAsync()
    {
        Execute.Sql("ALTER TABLE SeoGeoAuditResultScopes ADD DocumentType nvarchar(255) NULL, TemplateId int NULL;").Do();
        return Task.CompletedTask;
    }
}
