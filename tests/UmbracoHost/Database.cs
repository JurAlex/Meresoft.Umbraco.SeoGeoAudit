using Microsoft.Data.SqlClient;

internal sealed class Database : IAsyncDisposable
{
    internal static string Require(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value :
            throw new InvalidOperationException($"Missing {name} for isolated Umbraco tests.");

    private readonly string server = new SqlConnectionStringBuilder(Require("SEOGEO_TEST_SQLSERVER"))
        { InitialCatalog = "master", Pooling = false }.ConnectionString;
    private readonly string name = "SeoGeoTest_" + Guid.NewGuid().ToString("N");
    private bool created;
    internal string Connection => new SqlConnectionStringBuilder(server) { InitialCatalog = name, Pooling = true }.ConnectionString;

    internal async Task CreateAsync(CancellationToken ct)
    {
        await ExecuteAsync($"CREATE DATABASE [{name}]", ct);
        created = true;
    }

    private async Task ExecuteAsync(string sql, CancellationToken ct)
    {
        await using var db = new SqlConnection(server);
        await db.OpenAsync(ct);
        await using var command = new SqlCommand(sql, db) { CommandTimeout = 90 };
        await command.ExecuteNonQueryAsync(ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (!created || Environment.GetEnvironmentVariable("SEOGEO_TEST_KEEP") == "1") return;
        await ExecuteAsync($"ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}]", CancellationToken.None);
        created = false;
    }
}
