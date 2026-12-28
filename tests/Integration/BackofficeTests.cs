using System.Net;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Models;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Web;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

public sealed class BackofficeTests
{
    const string Runs = TestHost.Api + "/runs";

    [Fact]
    public async Task OwnerCanStopAndKeepOnlyFinishedWork()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var ct = limit.Token;
        await using var host = new TestHost { BeforePage = (id, token) =>
            id == 3 ? Task.Delay(Timeout.Infinite, token) : Task.CompletedTask };
        using var client = host.CreateClient();
        var start = await client.PostAsJsonAsync(Runs, new { siteId = 1, onlyChecks = new[] { "onpage.title.exists" } }, ct);
        var id = (await start.Content.ReadFromJsonAsync<RunAuditResponse>(ct))!.RunId;
        var path = Runs + "/" + id;
        var progress = path + "/progress";
        var cancel = path + "/cancel";
        var user = host.Services.GetRequiredService<IBackOfficeSecurityAccessor>().BackOfficeSecurity!.CurrentUser!;
        user.Id.Returns(7);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(progress, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync(cancel, null, ct)).StatusCode);
        user.Id.Returns(42);
        client.DefaultRequestHeaders.Authorization = new("Bearer", "other");
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync(cancel, null, ct)).StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Bearer", "integration");
        while ((await client.GetFromJsonAsync<JsonElement>(progress, ct)).GetProperty("processed").GetInt32() != 2)
            await Task.Delay(25, ct);
        (await client.PostAsync(cancel, null, ct)).EnsureSuccessStatusCode();
        RunDetailDto run;
        do
        {
            await Task.Delay(25, ct);
            run = (await client.GetFromJsonAsync<RunDetailDto>(path, ct))!;
        } while (run.Status == "Running");
        Assert.Equal("Cancelled", run.Status);
        Assert.False(run.HasScore);
        Assert.Equal(2, run.TotalChecks);
        Assert.Equal(2, (await client.GetFromJsonAsync<PageResponse<RunResultDto>>(path + "/results", ct))!.Total);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync(cancel, null, ct)).StatusCode);
        await using var scope = host.Services.CreateAsyncScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<AuditDbContext>().AuditSnapshots.ToListAsync(ct));
    }

    [Fact]
    public async Task DocumentHistoryIsScopedToItsKeyAndCulture()
    {
        await using var host = new TestHost { MultiSite = true };
        using var client = host.CreateClient();
        using var reference = host.Services.GetRequiredService<IUmbracoContextFactory>().EnsureUmbracoContext();
        var key = (await reference.UmbracoContext.Content!.GetByIdAsync(1))!.Key;
        await using var scope = host.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>();
        var first = await service.RunAsync(new AuditOptions { Full = true, SiteId = 1, Culture = "en-US", OnlyChecks = ["onpage.title.exists"] });
        var next = await service.RunAsync(new AuditOptions { Full = true, SiteId = 3, Culture = "fr-FR", OnlyChecks = ["onpage.title.exists"] });
        var path = TestHost.Api + "/page/" + key;
        var result = await client.GetFromJsonAsync<JsonElement>(path + "?culture=en-US");
        Assert.Equal(first.Id, result.GetProperty("history")[0].GetProperty("id").GetGuid());
        Assert.Equal(1, result.GetProperty("results").GetArrayLength());
        Assert.Equal(0, (await client.GetFromJsonAsync<JsonElement>(path + "?culture=fr-FR")).GetProperty("results").GetArrayLength());
        var diff = await client.GetFromJsonAsync<AuditDiffDto>($"{Runs}/{next.Id}/diff/{first.Id}");
        Assert.True(diff!.DifferentScopes);
        var filtered = await client.GetFromJsonAsync<PageResponse<RunResultDto>>($"{Runs}/{first.Id}/results?severity=Critical&category=OnPage&status=Failed&pageSize=1");
        Assert.Equal(key, Assert.Single(filtered!.Items).DocumentKey);
        client.DefaultRequestHeaders.Authorization = new("Bearer", "other");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(path)).StatusCode);
    }
}
