using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Meresoft.Umbraco.SeoGeoAudit.Data;

/// <summary>Maps audit records to the SQL Server schema created by the Umbraco migration.</summary>
public sealed class AuditDbContext(DbContextOptions<AuditDbContext> options) : DbContext(options)
{
    internal Engine.AuditProgress? Progress { get; set; }
    internal Dictionary<(int Site, string Culture), Engine.AuditScoring> SiteScores { get; } = [];

    /// <summary>Audit execution history.</summary>
    public DbSet<AuditRun> AuditRuns => Set<AuditRun>();

    /// <summary>Individual check outcomes.</summary>
    public DbSet<AuditRunCheckResult> AuditRunCheckResults => Set<AuditRunCheckResult>();

    /// <summary>Historical site health metrics.</summary>
    public DbSet<AuditSnapshot> AuditSnapshots => Set<AuditSnapshot>();

    /// <summary>Automatic fixes and rollback history.</summary>
    public DbSet<AuditFixLog> AuditFixLogs => Set<AuditFixLog>();

    /// <summary>Settings scoped by site and culture.</summary>
    public DbSet<AuditSetting> AuditSettings => Set<AuditSetting>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        var leases = b.Entity<ScheduleLease>().ToTable("SeoGeoAuditLeases");
        leases.HasKey(l => l.Name);
        leases.Property(l => l.Name).HasMaxLength(100);

        var contexts = b.Entity<ResultScope>().ToTable("SeoGeoAuditResultScopes");
        contexts.Property(s => s.EditorField).HasMaxLength(255);
        contexts.Property(s => s.Profile).HasMaxLength(Engine.ProfileSet.MaxNameLength);
        contexts.Property(s => s.DocumentType).HasMaxLength(255);
        contexts.HasKey(s => s.ResultId);
        contexts.Property(s => s.Culture).HasMaxLength(20);
        contexts.HasIndex(s => new { s.RunId, s.SiteId, s.Culture });
        contexts.HasOne<AuditRunCheckResult>().WithOne().HasForeignKey<ResultScope>(s => s.ResultId).OnDelete(DeleteBehavior.Cascade);

        var runs = b.Entity<AuditRun>().ToTable("SeoGeoAuditRuns");
        runs.Property(r => r.Status).IsConcurrencyToken();
        runs.Property<bool?>("IsSiteAudit");
        runs.Property<int?>("OwnerUserId");
        runs.Property<int?>("PlannedPages");
        runs.Property<int?>("ProcessedPages");
        runs.Property<DateTime?>("LastActivityUtc");
        runs.HasIndex("Status", "LastActivityUtc").HasDatabaseName("IX_AuditActivity");
        runs.Property<string?>(RunMetrics.Column).HasColumnType("nvarchar(max)");
        runs.HasIndex(r => new { r.SiteId, r.StartedAtUtc }).HasDatabaseName("IX_SeoGeoAuditRuns_Site_Started");
        runs.Property(r => r.Culture).HasMaxLength(20);
        runs.Property(r => r.HealthScore).HasPrecision(5, 2);

        var results = b.Entity<AuditRunCheckResult>().ToTable("SeoGeoAuditRunCheckResults");
        results.HasIndex(r => new { r.AuditRunId, r.CheckId }).HasDatabaseName("IX_CheckResults_Run_Check");
        results.HasIndex(r => new { r.DocumentId, r.CheckId }).HasDatabaseName("IX_CheckResults_Doc_Check");
        results.Property(r => r.CheckId).HasMaxLength(100);
        results.Property(r => r.PageUrl).HasMaxLength(2048);
        results.Property(r => r.DetailsJson).HasColumnType("nvarchar(max)");

        var snapshots = b.Entity<AuditSnapshot>().ToTable("SeoGeoAuditSnapshots");
        snapshots.Property<Guid?>("RunId");
        snapshots.Property<string?>("Culture").HasMaxLength(20);
        snapshots.Property<int?>("ScoreVersion");
        snapshots.HasIndex("RunId", "SiteId", "Culture", "ScoreVersion").IsUnique()
            .HasFilter("RunId IS NOT NULL").HasDatabaseName("IX_AuditSnapshot_Identity");
        snapshots.Property(s => s.HealthScore).HasPrecision(5, 2);
        snapshots.Property(s => s.CategoryScoresJson).HasColumnType("nvarchar(max)");

        var logs = b.Entity<AuditFixLog>().ToTable("SeoGeoAuditFixLogs");
        logs.HasIndex(l => l.CheckResultId).HasDatabaseName("IX_AuditFixLogs_Result");
        logs.HasIndex(l => new { l.CheckId, l.DocumentId }).HasDatabaseName("IX_FixLogs_Check_Doc");
        logs.Property(l => l.CheckId).HasMaxLength(100);
        logs.Property(l => l.Culture).HasMaxLength(20);
        logs.Property(l => l.BeforeJson).HasColumnType("nvarchar(max)");
        logs.Property(l => l.AfterJson).HasColumnType("nvarchar(max)");

        var settings = b.Entity<AuditSetting>().ToTable("SeoGeoAuditSettings");
        settings.Property(s => s.Culture).HasMaxLength(20);
        settings.Property(s => s.Key).HasMaxLength(200);
        // Include global settings with a null site or culture in the unique index.
        settings.HasIndex(s => new { s.SiteId, s.Culture, s.Key })
            .HasDatabaseName("IX_Settings_Site_Culture_Key").IsUnique().HasFilter(null);
        settings.Property(s => s.ValueJson).HasColumnType("nvarchar(max)");
    }
}
