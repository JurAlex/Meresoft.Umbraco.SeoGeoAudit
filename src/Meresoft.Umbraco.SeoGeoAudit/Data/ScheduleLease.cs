using Microsoft.Data.SqlClient;

namespace Meresoft.Umbraco.SeoGeoAudit.Data;

internal sealed record ScheduleLease(string Name, Guid? OwnerId, DateTime ExpiresUtc, DateTime? OccurrenceUtc);

/// <summary>Coordinates the scheduler between the servers of one site.</summary>
internal interface ILeaseStore
{
    Task<bool> AcquireAsync(Guid owner, DateTime occurrence, CancellationToken ct);
    Task<bool> RenewAsync(Guid owner, CancellationToken ct);
    Task<bool> ReleaseAsync(Guid owner, CancellationToken ct);
}

// One conditional write elects a single owner. Keep the last occurrence even after
// release, so a delayed second scheduler cannot replay an already started tick.
internal sealed class LeaseStore(string connection, TimeProvider clock, string name = "scheduler") : ILeaseStore
{
    internal static readonly TimeSpan Duration = TimeSpan.FromMinutes(2);

    public Task<bool> AcquireAsync(Guid owner, DateTime occurrence, CancellationToken ct) =>
        WriteAsync("""
            UPDATE SeoGeoAuditLeases SET OwnerId=@owner, ExpiresUtc=@until, OccurrenceUtc=@tick
            WHERE Name=@name AND (OwnerId IS NULL OR ExpiresUtc<=@now)
              AND (OccurrenceUtc IS NULL OR OccurrenceUtc<@tick)
            """, owner, occurrence, ct);

    public Task<bool> RenewAsync(Guid owner, CancellationToken ct) =>
        WriteAsync("""
            UPDATE SeoGeoAuditLeases SET ExpiresUtc=@until
            WHERE Name=@name AND OwnerId=@owner AND ExpiresUtc>@now
            """, owner, null, ct);

    public Task<bool> ReleaseAsync(Guid owner, CancellationToken ct) =>
        WriteAsync("UPDATE SeoGeoAuditLeases SET OwnerId=NULL WHERE Name=@name AND OwnerId=@owner", owner, null, ct);

    private async Task<bool> WriteAsync(string sql, Guid owner, DateTime? tick, CancellationToken ct)
    {
        await using var db = new SqlConnection(connection);
        await db.OpenAsync(ct);
        await using var command = new SqlCommand(sql, db) { CommandTimeout = 10 };
        var now = clock.GetUtcNow().UtcDateTime;
        command.Parameters.AddWithValue("@name", name);
        command.Parameters.AddWithValue("@owner", owner);
        command.Parameters.Add("@now", System.Data.SqlDbType.DateTime2).Value = now;
        command.Parameters.Add("@until", System.Data.SqlDbType.DateTime2).Value = now + Duration;
        if (tick != null) command.Parameters.Add("@tick", System.Data.SqlDbType.DateTime2).Value = tick.Value;
        return await command.ExecuteNonQueryAsync(ct) == 1;
    }
}
