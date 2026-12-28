using System.Net;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Models;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.Extensions.Options;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

public sealed class SiteDiscoveryTests
{
    private const string Runs = TestHost.Api + "/runs";

    [Fact]
    public async Task SharedHostUnifiesPagesAndPreservesTreeGrants()
    {
        await using var host = new TestHost { MultiSite = true, SharedHost = true };
        using var client = host.CreateClient();
        var scope = await client.GetFromJsonAsync<JsonElement>(Runs + "/scope");
        var site = Assert.Single(scope.GetProperty("sites").EnumerateArray());
        Assert.Equal(1, site.GetProperty("id").GetInt32());
        Assert.Equal(2, site.GetProperty("cultures").GetArrayLength());
        await using var services = host.Services.CreateAsyncScope();
        var run = await services.ServiceProvider.GetRequiredService<ISeoGeoAuditService>()
            .RunAsync(new AuditOptions { Full = true, SiteId = 1, OnlyChecks = ["onpage.title.exists"] });
        var rows = await client.GetFromJsonAsync<PageResponse<RunResultDto>>($"{Runs}/{run.Id}/results");
        Assert.Equal(5, rows!.Items.Count);
        Assert.All(rows.Items, row => Assert.Equal(1, row.SiteId));
        Assert.Contains(rows.Items, row => row.DocumentId == 3);
        var dashboard = await client.GetFromJsonAsync<JsonElement>(TestHost.Api + "/dashboard?siteId=1&categories=OnPage");
        Assert.Single(dashboard.GetProperty("sites").EnumerateArray());
        Assert.Equal(5, dashboard.GetProperty("items")[0].GetProperty("totalChecks").GetInt32());
        var page = await client.GetFromJsonAsync<JsonElement>(TestHost.Api + "/page/3?culture=en-US");
        Assert.Equal(1, page.GetProperty("results")[0].GetProperty("siteId").GetInt32());
        client.DefaultRequestHeaders.Authorization = new("Bearer", "editor");
        Assert.Empty((await client.GetFromJsonAsync<JsonElement>(Runs + "/scope")).GetProperty("sites").EnumerateArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(Runs, new { siteId = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Runs}/{run.Id}/results")).StatusCode);
    }

    [Fact]
    public async Task BoundSubpathPreservesIndependentSiteOnSameHost()
    {
        await using var host = new TestHost { MultiSite = true, SharedHost = true, PathBinding = true };
        using var client = host.CreateClient();
        var scope = await client.GetFromJsonAsync<JsonElement>(Runs + "/scope");
        Assert.Equal(2, scope.GetProperty("sites").GetArrayLength());
    }

    [Fact]
    public async Task HistoricTreeReportsRemainAvailableWhenCombined()
    {
        await using var host = new TestHost { MultiSite = true, SharedHost = true };
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var mapping = sp.GetRequiredService<IOptions<SiteDiscoveryOptions>>().Value.RootMappings;
        mapping[3] = 3;
        var run = await sp.GetRequiredService<ISeoGeoAuditService>()
            .RunAsync(new AuditOptions { Full = true, SiteId = 3, OnlyChecks = ["onpage.title.exists"] });
        mapping.Clear();
        var history = await client.GetFromJsonAsync<PageResponse<RunDetailDto>>(Runs + "?siteId=1");
        Assert.Equal(run.Id, Assert.Single(history!.Items).Id);
        var report = await client.GetFromJsonAsync<JsonElement>(TestHost.Api + "/dashboard?siteId=1&categories=OnPage");
        Assert.Equal(1, Assert.Single(report.GetProperty("sites").EnumerateArray()).GetProperty("siteId").GetInt32());
        Assert.Equal(2, report.GetProperty("items")[0].GetProperty("totalChecks").GetInt32());
    }

    [Theory]
    [InlineData(false, false, 2)]
    [InlineData(false, true, 1)]
    [InlineData(true, false, 1)]
    public async Task RootVisibilityDependsOnAddressAndRouting(bool shared, bool hidden, int count)
    {
        await using var host = new TestHost { MultiSite = true, SharedHost = shared, ServiceTree = hidden };
        using var client = host.CreateClient();
        var scope = await client.GetFromJsonAsync<JsonElement>(Runs + "/scope");
        Assert.Equal(count, scope.GetProperty("sites").GetArrayLength());
    }

    [Fact]
    public async Task ExplicitPrimarySeparatesSitesAndMissingTargetFailsClosed()
    {
        await using var host = new TestHost { MultiSite = true, SharedHost = true };
        using var client = host.CreateClient();
        var sp = host.Services;
        var mapping = sp.GetRequiredService<IOptions<SiteDiscoveryOptions>>().Value.RootMappings;
        mapping[3] = 3;
        mapping[1] = 1;
        Assert.Equal(2, (await client.GetFromJsonAsync<JsonElement>(Runs + "/scope")).GetProperty("sites").GetArrayLength());
        mapping[3] = 99;
        await using var scope = sp.CreateAsyncScope();
        await Assert.ThrowsAsync<InvalidOperationException>(() => SiteDiscovery.ReadAsync(scope.ServiceProvider, default));
    }
}
