using System.Net;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

/// <summary>Behavior that depends on the site the plugin is installed in: its database, administrators and proxies.</summary>
public sealed class HostingTests
{
    private const string Sqlite = "Microsoft.Data.Sqlite";

    private static IConfigurationRoot Config(string? connection, string? provider) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:umbracoDbDSN"] = connection, ["ConnectionStrings:umbracoDbDSN_ProviderName"] = provider
        }).Build();

    [Theory]
    [InlineData(null, null, true)]
    [InlineData("Server=db", null, true)]
    [InlineData("Server=db", "Microsoft.Data.SqlClient", true)]
    [InlineData("Data Source=site.db", Sqlite, false)]
    [InlineData("Server=db", "Npgsql", false)]
    public void OnlySqlServerIsSupported(string? connection, string? provider, bool supported) =>
        Assert.Equal(supported, new AuditDatabase(Config(connection, provider)).Supported);

    [Fact]
    public void DatabaseChosenInTheInstallerIsUsedWithoutARestart()
    {
        var config = Config(null, null);
        var database = new AuditDatabase(config);
        Assert.True(string.IsNullOrEmpty(database.ConnectionString));
        config["ConnectionStrings:umbracoDbDSN"] = "Server=chosen";
        Assert.Equal("Server=chosen", database.ConnectionString);
        config["ConnectionStrings:umbracoDbDSN_ProviderName"] = Sqlite;
        Assert.False(database.Supported);
    }

    private static TestHost OnSqlite() => new()
    {
        ServicesSetup = s => s.AddSingleton(new AuditDatabase(Config("Data Source=site.db", Sqlite)))
    };

    [Theory]
    [InlineData("/runs")]
    [InlineData("/runs/scope")]
    [InlineData("/dashboard")]
    [InlineData("/settings")]
    [InlineData("/settings/profiles")]
    [InlineData("/page/1?culture=en-US")]
    [InlineData("/analytics/1")]
    [InlineData("/integrations/sites")]
    public async Task UnsupportedDatabaseIsExplainedOnEveryPage(string path)
    {
        await using var host = OnSqlite();
        using var client = host.CreateClient();
        using var response = await client.GetAsync(TestHost.Api + path);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("SQL Server", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task UnsupportedDatabaseDoesNotBypassPermissions()
    {
        await using var host = OnSqlite();
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", "reader");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(TestHost.Api + "/settings")).StatusCode);
    }

    [Fact]
    public async Task DiagnosticsNameTheUnsupportedDatabase()
    {
        await using var host = OnSqlite();
        using var client = host.CreateClient();
        var report = await client.GetFromJsonAsync<JsonElement>(TestHost.Api + "/health");
        Assert.Equal("Degraded", report.GetProperty("status").GetString());
        var checks = report.GetProperty("checks");
        Assert.Equal("Unsupported", checks.GetProperty("database").GetString());
        Assert.Contains("SQL Server", checks.GetProperty("databaseReason").GetString());
        Assert.Equal("Disabled", checks.GetProperty("scheduler").GetString());
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task BackgroundWorkWaitsForTheTables(bool ready, int expected)
    {
        var service = Substitute.For<ISeoGeoAuditService>();
        service.RunAsync(default!, default).ReturnsForAnyArgs(new AuditRun());
        await using var host = new TestHost
        {
            OptionsSetup = o => { o.Schedule.Enabled = true; o.Schedule.Cron = "* * * * *"; },
            ServicesSetup = s =>
            {
                s.AddSingleton(service);
                s.AddSingleton(new AuditDatabase(Config("Server=db", null)) { Ready = ready });
            }
        };
        using var client = host.CreateClient();
        var clock = new StepClock(new(2026, 1, 1, 0, 0, 30, TimeSpan.Zero));
        using var scheduler = ActivatorUtilities.CreateInstance<AuditScheduler>(host.Services, clock);
        await scheduler.StartAsync(default);
        for (var i = 0; i < 2; i++) await clock.StepAsync();
        await scheduler.StopAsync(default);
        Assert.Equal(expected > 0, service.ReceivedCalls().Any());
        if (!ready) Assert.False(scheduler.LastTickFailed);
    }

    public static TheoryData<string> Pages => ["/runs", "/runs/scope", "/dashboard", "/settings", "/settings/profiles",
        "/page/1?culture=en-US", "/analytics/1", "/integrations/sites", "/health", "/runs/11111111-1111-1111-1111-111111111111/results"];

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task AnswersAreNeverCached(string path)
    {
        await using var host = new TestHost
        {
            ServicesSetup = s => s.AddSingleton(Substitute.For<global::Umbraco.Cms.Core.Services.IContentTypeService>())
        };
        using var client = host.CreateClient();
        using var response = await client.GetAsync(TestHost.Api + path);
        Assert.True(response.Headers.CacheControl?.NoStore, $"{path}: {(int)response.StatusCode}");
    }

    [Fact]
    public async Task EveryControllerSharesTheCommonRules()
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        var controllers = host.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>().Select(a => a.ControllerTypeInfo.AsType())
            .Where(t => t.Assembly == typeof(AuditDatabase).Assembly).Distinct().ToArray();
        Assert.Equal(13, controllers.Length);
        Assert.All(controllers, type => Assert.Equal("AuditControllerBase", type.BaseType!.Name));
    }

    [Theory]
    [InlineData("connector", HttpStatusCode.Forbidden)]
    [InlineData("integration", HttpStatusCode.BadRequest)]
    public async Task OnlyAdministratorsConnectSearchConsole(string token, HttpStatusCode expected)
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(TestHost.Api + "/integrations/sites")).StatusCode);
        foreach (var path in new[] { "authorize", "callback?code=a&state=b" })
            Assert.Equal(expected, (await client.GetAsync("/umbraco/backoffice/seogeoaudit/gsc/" + path)).StatusCode);
    }

    [Theory]
    [InlineData(4096, HttpStatusCode.NoContent)]
    [InlineData(4097, HttpStatusCode.BadRequest)]
    public async Task AccessTokenHasAMaximumLength(int length, HttpStatusCode expected)
    {
        await using var host = new TestHost
        {
            ServicesSetup = s => s.AddScoped<Integrations.BusinessProfile.BusinessProfileClient>()
        };
        using var client = host.CreateClient();
        host.Services.GetRequiredService<IOptions<ExternalServicesOptions>>().Value.Sites[1] =
            new SiteIntegration { Domain = "example.test", BusinessLocation = "locations/123" };
        using var response = await client.PutAsJsonAsync(TestHost.Api + "/integrations/1/business-profile", new string('x', length));
        Assert.Equal(expected, response.StatusCode);
        await using var scope = host.Services.CreateAsyncScope();
        Assert.Equal(expected == HttpStatusCode.NoContent,
            scope.ServiceProvider.GetRequiredService<AuditDbContext>().AuditSettings.Any(s => s.SiteId == 1));
    }
}
