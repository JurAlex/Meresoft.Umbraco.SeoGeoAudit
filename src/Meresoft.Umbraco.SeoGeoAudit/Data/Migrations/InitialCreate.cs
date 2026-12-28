using Umbraco.Cms.Infrastructure.Migrations;

namespace Meresoft.Umbraco.SeoGeoAudit.Data.Migrations;

/// <summary>Creates the SQL Server audit tables and indexes.</summary>
public sealed class InitialCreate(IMigrationContext ctx) : AsyncMigrationBase(ctx)
{
    protected override Task MigrateAsync()
    {
        Execute.Sql("""
            CREATE TABLE SeoGeoAuditRuns (
                Id uniqueidentifier PRIMARY KEY,
                StartedAtUtc datetime2 NOT NULL,
                FinishedAtUtc datetime2 NULL,
                Status int NOT NULL,
                [Trigger] int NOT NULL,
                SiteId int NULL,
                Culture nvarchar(20) NULL,
                TotalChecks int NOT NULL,
                PassedChecks int NOT NULL,
                FailedChecks int NOT NULL,
                HealthScore decimal(5,2) NOT NULL,
                ErrorMessage nvarchar(max) NULL
            );
            CREATE INDEX IX_SeoGeoAuditRuns_Site_Started ON SeoGeoAuditRuns(SiteId, StartedAtUtc);

            CREATE TABLE SeoGeoAuditRunCheckResults (
                Id uniqueidentifier PRIMARY KEY,
                AuditRunId uniqueidentifier NOT NULL,
                CheckId nvarchar(100) NOT NULL,
                Category int NOT NULL,
                Severity int NOT NULL,
                Status int NOT NULL,
                Message nvarchar(max) NULL,
                PageUrl nvarchar(2048) NULL,
                DocumentId int NULL,
                DetailsJson nvarchar(max) NULL,
                DurationMs bigint NOT NULL
            );
            CREATE INDEX IX_CheckResults_Run_Check ON SeoGeoAuditRunCheckResults(AuditRunId, CheckId);
            CREATE INDEX IX_CheckResults_Doc_Check ON SeoGeoAuditRunCheckResults(DocumentId, CheckId);

            CREATE TABLE SeoGeoAuditSnapshots (
                Id uniqueidentifier PRIMARY KEY,
                SiteId int NOT NULL,
                CapturedAtUtc datetime2 NOT NULL,
                HealthScore decimal(5,2) NOT NULL,
                CategoryScoresJson nvarchar(max) NOT NULL,
                TotalChecks int NOT NULL,
                FailedChecks int NOT NULL,
                CriticalCount int NOT NULL,
                WarningCount int NOT NULL,
                InfoCount int NOT NULL
            );

            CREATE TABLE SeoGeoAuditFixLogs (
                Id uniqueidentifier PRIMARY KEY,
                CheckResultId uniqueidentifier NOT NULL,
                CheckId nvarchar(100) NOT NULL,
                DocumentId int NOT NULL,
                Culture nvarchar(20) NOT NULL,
                BeforeJson nvarchar(max) NOT NULL,
                AfterJson nvarchar(max) NOT NULL,
                AppliedByUserId int NOT NULL,
                AppliedAtUtc datetime2 NOT NULL,
                IsRolledBack bit NOT NULL,
                RolledBackAtUtc datetime2 NULL,
                RolledBackByUserId int NULL
            );
            CREATE INDEX IX_FixLogs_Check_Doc ON SeoGeoAuditFixLogs(CheckId, DocumentId);

            CREATE TABLE SeoGeoAuditSettings (
                Id uniqueidentifier PRIMARY KEY,
                SiteId int NULL,
                Culture nvarchar(20) NULL,
                [Key] nvarchar(200) NOT NULL,
                ValueJson nvarchar(max) NOT NULL,
                UpdatedAtUtc datetime2 NOT NULL,
                UpdatedByUserId int NOT NULL
            );
            CREATE UNIQUE INDEX IX_Settings_Site_Culture_Key ON SeoGeoAuditSettings(SiteId, Culture, [Key]);
            """).Do();

        return Task.CompletedTask;
    }
}
