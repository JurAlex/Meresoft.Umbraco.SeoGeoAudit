using System.Net;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Umbraco.Cms.Core.Services;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

public sealed class AutoFixTests
{
    [Fact]
    public async Task AdminHasNoMutationRoutesOrHandlers()
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var checks = sp.GetRequiredService<IAuditCheckRegistry>().GetAll();
        Assert.Equal(96, checks.Count);
        Assert.Empty(sp.GetServices<IAutoFix>());
        Assert.Null(await sp.GetRequiredService<IAuthorizationPolicyProvider>().GetPolicyAsync("SeoGeoAudit.ApplyFix"));
        foreach (var check in checks)
        {
            Assert.False(check.AutoFixable);
            await Assert.ThrowsAsync<NotSupportedException>(() => check.ApplyFixAsync(null!, default));
        }
        var api = TestHost.Api + "/fix/";
        var id = Guid.NewGuid();
        foreach (var path in new[] { id + "/preview", "history/1?culture=en-US" })
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(api + path)).StatusCode);
        foreach (var path in new[] { "options", id.ToString(), id + "/rollback" })
            Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(api + path, new[] { id })).StatusCode);
    }

    [Fact]
    public async Task FormerlyFixableFindingsCannotChangeContentMediaOrFiles()
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var service = sp.GetRequiredService<ISeoGeoAuditService>();
        var db = sp.GetRequiredService<AuditDbContext>();
        var llms = Path.Combine(Path.GetDirectoryName(host.Robots)!, "llms.txt");
        await File.WriteAllTextAsync(llms, "Existing index");
        await File.WriteAllTextAsync(host.Robots, "User-agent: *");
        var run = await service.RunAsync(new AuditOptions { Full = true, IncludeGeo = true,
            OnlyChecks = ["tech.robots.sitemap-link","geo.llms-txt.exists","onpage.title.exists","umbraco.media.alt-missing"] });
        var rows = await db.AuditRunCheckResults.Where(r => r.AuditRunId == run.Id).ToListAsync();
        Assert.Contains(rows, r => r.Status == AuditStatus.Failed);
        foreach (var row in rows)
        {
            var result = await service.ApplyFixAsync(row.Id, 42);
            Assert.False(result.Success);
            Assert.Equal("not_supported", result.ErrorCode);
            Assert.Null(result.FixLogId);
        }
        Assert.Equal("Existing index", await File.ReadAllTextAsync(llms));
        Assert.Equal("User-agent: *", await File.ReadAllTextAsync(host.Robots));
        Assert.Empty(await db.AuditFixLogs.ToListAsync());
        foreach (var store in new object[] { sp.GetRequiredService<IContentService>(), sp.GetRequiredService<IMediaService>() })
            Assert.DoesNotContain(store.ReceivedCalls(), call =>
                new[] { "Save", "Publish", "Delete", "Move", "Create", "Rollback" }.Any(prefix =>
                    call.GetMethodInfo().Name.StartsWith(prefix, StringComparison.Ordinal)));
    }
}
