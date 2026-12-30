using Meresoft.Umbraco.SeoGeoAudit.Composer;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Infrastructure.Migrations;
using Umbraco.Cms.Infrastructure.Persistence;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

/// <summary>Runs only when SEOGEO_SQLSERVER holds a connection string for a disposable SQL Server.</summary>
public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (SqlServerDatabase.Server == null) Skip = "SEOGEO_SQLSERVER is not set";
    }
}

/// <summary>A temporary database with the schema of the plugin's own migrations. Only this database is dropped.</summary>
public sealed class SqlServerDatabase : IAsyncDisposable
{
    public static string? Server => Environment.GetEnvironmentVariable("SEOGEO_SQLSERVER") is { Length: > 0 } value ? value : null;

    private readonly string name = "SeoGeoTest_" + Guid.NewGuid().ToString("N");
    private string Connect(string database) => new SqlConnectionStringBuilder(Server) { InitialCatalog = database }.ConnectionString;

    public string Connection => Connect(name);

    public AuditDbContext Context() => new(new DbContextOptionsBuilder<AuditDbContext>().UseSqlServer(Connection).Options);

    public static async Task<SqlServerDatabase> CreateAsync(Func<string, string, Task>? afterStep = null, string? stopAt = null)
    {
        var database = new SqlServerDatabase();
        await ExecuteAsync(database.Connect("master"), $"CREATE DATABASE [{database.name}]; ALTER DATABASE [{database.name}] SET RECOVERY SIMPLE");
        try
        {
            await database.UpgradeAsync(null, afterStep, stopAt);
            return database;
        }
        catch
        {
            await database.DisposeAsync();
            throw;
        }
    }

    // Collects the statements of the production migrations in their order.
    internal async Task<int> UpgradeAsync(string? from, Func<string, string, Task>? afterStep = null, string? stopAt = null)
    {
        var statements = new List<string>();
        var target = Substitute.For<IUmbracoDatabase>();
        target.Execute(Arg.Do<string>(statements.Add), Arg.Any<object[]>()).Returns(0);
        var context = Substitute.For<IMigrationContext>();
        context.Database.Returns(target);
        context.Logger.Returns(NullLogger<IMigrationContext>.Instance);
        // The user group update fails here, which must not stop the steps that follow.
        await using var services = new ServiceCollection().AddSingleton(Substitute.For<IUserGroupService>()).BuildServiceProvider();
        var plan = AuditMigrationHandler.Plan();
        var applied = 0;
        for (var state = from ?? plan.InitialState; plan.Transitions.TryGetValue(state, out var step) && step != null; state = step.TargetState)
        {
            statements.Clear();
            await ((AsyncMigrationBase)ActivatorUtilities.CreateInstance(services, step.MigrationType, context)).RunAsync();
            foreach (var statement in statements) await ExecuteAsync(Connection, statement);
            if (afterStep != null) await afterStep(Connection, step.TargetState);
            applied++;
            if (step.TargetState == stopAt) return applied;
        }
        return applied;
    }

    public static async Task ExecuteAsync(string connection, string sql)
    {
        await using var db = new SqlConnection(connection);
        await db.OpenAsync();
        await using var command = new SqlCommand(sql, db) { CommandTimeout = 300 };
        await command.ExecuteNonQueryAsync();
    }

    public async ValueTask DisposeAsync()
    {
        SqlConnection.ClearPool(new SqlConnection(Connection));
        await ExecuteAsync(Connect("master"), $"ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}]");
    }
}
