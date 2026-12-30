using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

/// <summary>Queries that EF InMemory accepts whether or not SQL Server can run them.</summary>
public sealed class SqlServerTests
{
    private static TestHost Host(SqlServerDatabase database) => new() { ConfigureDatabase = o => o.UseSqlServer(database.Connection) };

    [SqlServerFact]
    public async Task MigrationsCreateEveryMappedColumn()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await using var db = database.Context();
        foreach (var table in db.Model.GetEntityTypes())
        {
            var columns = string.Join(',', table.GetProperties().Select(p => $"[{p.GetColumnName()}]"));
            await SqlServerDatabase.ExecuteAsync(database.Connection, $"SELECT TOP 0 {columns} FROM [{table.GetTableName()}]");
        }
    }

    [SqlServerFact]
    public async Task HealthNoticesAnyMissingTable()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await using var host = new TestHost
        {
            ConfigureDatabase = o => o.UseSqlServer(database.Connection), OptionsSetup = o => o.Schedule.Enabled = false
        };
        using var client = host.CreateClient();
        async Task<string?> DatabaseAsync() => (await client.GetFromJsonAsync<JsonElement>(TestHost.Api + "/health"))
            .GetProperty("checks").GetProperty("database").GetString();
        await using var db = database.Context();
        var unnoticed = new List<string>();
        foreach (var table in db.Model.GetEntityTypes().Select(t => t.GetTableName()!).ToArray())
        {
            await SqlServerDatabase.ExecuteAsync(database.Connection, $"EXEC sp_rename '{table}', '{table}_away'");
            if (await DatabaseAsync() != "Unavailable") unnoticed.Add(table);
            await SqlServerDatabase.ExecuteAsync(database.Connection, $"EXEC sp_rename '{table}_away', '{table}'");
        }
        Assert.Empty(unnoticed);
        Assert.Equal("Ready", await DatabaseAsync());
    }

    [SqlServerFact]
    public async Task ExportReadsTheSameReportFromSqlServer()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await using var host = Host(database);
        using var client = host.CreateClient();
        Guid id;
        await using (var db = database.Context()) id = await ExportTests.SeedAsync(db, 3000);

        var report = await client.GetFromJsonAsync<JsonElement>($"{TestHost.Api}/runs/{id}/export?format=json");
        var rows = report.GetProperty("results").EnumerateArray().ToArray();
        Assert.Equal(3000, rows.Select(r => r.GetProperty("Id").GetGuid()).Distinct().Count());
        Assert.Equal(3000, rows.Length);
        Assert.Equal(2700, report.GetProperty("contexts").EnumerateObject().Count());
        var severities = rows.Select(r => r.GetProperty("Severity").GetInt32()).ToArray();
        Assert.Equal(severities.Order(), severities);

        var csv = await client.GetStringAsync($"{TestHost.Api}/runs/{id}/export");
        Assert.Equal(3001, csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);

        // The sections must agree with the filters of the report page.
        var markdown = await client.GetStringAsync($"{TestHost.Api}/runs/{id}/export?format=md");
        foreach (var (section, target) in new[] { ("Fix in Umbraco", "Umbraco"), ("Developer", "Developer"), ("Recommendations", "Recommendation") })
        {
            var page = await client.GetFromJsonAsync<JsonElement>($"{TestHost.Api}/runs/{id}/results?target={target}&pageSize=1");
            var total = page.GetProperty("total").GetInt32();
            Assert.True(total > 0);
            Assert.Contains($"## {section} ({total})", markdown);
        }
    }
}
