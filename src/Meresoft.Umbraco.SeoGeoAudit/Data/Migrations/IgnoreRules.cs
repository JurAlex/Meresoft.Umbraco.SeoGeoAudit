using Umbraco.Cms.Infrastructure.Migrations;

namespace Meresoft.Umbraco.SeoGeoAudit.Data.Migrations;

/// <summary>Stores findings that the site owner has accepted.</summary>
public sealed class IgnoreRules(IMigrationContext context) : AsyncMigrationBase(context)
{
    protected override Task MigrateAsync()
    {
        Execute.Sql("""
            CREATE TABLE SeoGeoAuditIgnoreRules (
                Id uniqueidentifier PRIMARY KEY,
                RootId int NOT NULL,
                CheckId nvarchar(100) NOT NULL,
                DocumentType nvarchar(255) NULL,
                DocumentId int NULL,
                Reason nvarchar(500) NOT NULL,
                ExpiresAtUtc datetime2 NULL,
                CreatedAtUtc datetime2 NOT NULL,
                CreatedByUserId int NOT NULL,
                CreatedBy nvarchar(255) NOT NULL
            );
            CREATE INDEX IX_SeoGeoAuditIgnoreRules_Root ON SeoGeoAuditIgnoreRules(RootId, CheckId);
            """).Do();
        return Task.CompletedTask;
    }
}
