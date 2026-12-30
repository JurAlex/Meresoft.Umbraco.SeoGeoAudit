using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.EntityFrameworkCore;

namespace Meresoft.Umbraco.SeoGeoAudit.Data.Repositories;

/// <summary>Persists audit runs and retrieves site history.</summary>
public sealed class AuditRunRepository(AuditExecutionState state, AuditDbContext db, RunActivity? activity = null, TimeProvider? clock = null)
    : IAuditRunRepository, IDisposable
{
    /// <summary>Creates a standalone repository with private execution state.</summary>
    public AuditRunRepository(AuditDbContext db, RunActivity? activity = null, TimeProvider? clock = null)
        : this(new AuditExecutionState(), db, activity, clock) { }

    private readonly HashSet<Guid> owned = [];

    public async Task<AuditRun> CreateAsync(AuditRun run, CancellationToken ct)
    {
        db.AuditRuns.Add(run);
        db.Entry(run).Property<DateTime?>("LastActivityUtc").CurrentValue =
            (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        if (run.Status == AuditRunStatus.Running && activity != null)
        {
            owned.Add(run.Id);
            activity.Active.TryAdd(run.Id, 0);
        }
        return run;
    }

    public async Task UpdateAsync(AuditRun run, CancellationToken ct)
    {
        var entry = db.Entry(run);
        if (entry.State == EntityState.Detached)
        {
            var stored = await db.AuditRuns.FindAsync([run.Id], ct) ?? throw new InvalidOperationException("Missing run");
            if (stored.Status != AuditRunStatus.Running) return;
            db.Entry(stored).CurrentValues.SetValues(run);
            run = stored;
        }

        if (run.Status == AuditRunStatus.Completed &&
            !await db.AuditSnapshots.AnyAsync(s => EF.Property<Guid?>(s, "RunId") == run.Id, ct))
        {
            if (state.SiteScores.Count > 0)
                foreach (var (key, score) in state.SiteScores)
                    AddSnapshot(run, key.Site, key.Culture, score.Finish());
            else if (run.SiteId is int site &&
                     db.Entry(run).Property<string?>(RunMetrics.Column).CurrentValue is { } json)
                AddSnapshot(run, site, run.Culture ?? "", System.Text.Json.JsonSerializer.Deserialize<AuditMetrics>(json)!);
        }
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            foreach (var pending in db.ChangeTracker.Entries<AuditSnapshot>().Where(e => e.State == EntityState.Added).ToArray())
                pending.State = EntityState.Detached;
            throw;
        }
        if (run.Status != AuditRunStatus.Running)
        {
            state.SiteScores.Clear();
            if (owned.Remove(run.Id)) activity?.Active.TryRemove(run.Id, out _);
        }
    }

    private void AddSnapshot(AuditRun run, int site, string culture, AuditMetrics metrics)
    {
        var snapshot = metrics.Snapshot(site, run.FinishedAtUtc!.Value);
        var entry = db.AuditSnapshots.Add(snapshot);
        entry.Property<Guid?>("RunId").CurrentValue = run.Id;
        entry.Property<string?>("Culture").CurrentValue = culture;
        entry.Property<int?>("ScoreVersion").CurrentValue = metrics.Version;
    }

    public void Dispose()
    {
        foreach (var id in owned) activity?.Active.TryRemove(id, out _);
    }

    public async Task<AuditRun?> GetAsync(Guid id, CancellationToken ct) =>
        await db.AuditRuns.FindAsync([id], ct);

    public async Task<IReadOnlyList<AuditRun>> GetRecentAsync(int siteId, int limit, CancellationToken ct) =>
        await db.AuditRuns.AsNoTracking().Where(r => r.SiteId == siteId ||
                db.Set<ResultScope>().Any(s => s.RunId == r.Id && s.SiteId == siteId))
            .OrderByDescending(r => r.StartedAtUtc).Take(limit).ToListAsync(ct);
}
