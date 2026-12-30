using System.Net;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

public sealed class SettingsLimitsTests
{
    [Fact]
    public async Task RejectedSettingsArePrivateAndNeverWritten()
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        var input = new SeoGeoAuditOptions();
        input.Scope.ExcludePaths = [" "];
        input.Integrations.PageSpeedInsights.ApiKey = new string('s', 8193);
        using var response = await client.PutAsJsonAsync(TestHost.Api + "/settings", input);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain("ssss", await response.Content.ReadAsStringAsync());
        Assert.True(response.Headers.CacheControl?.NoStore);
        await using var scope = host.Services.CreateAsyncScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<AuditDbContext>().AuditSettings.AnyAsync());
        foreach (var url in new[] { TestHost.Api + "/settings", TestHost.Api + "/runs",
            TestHost.Api + "/runs/" + Guid.NewGuid() + "/export", "/umbraco/backoffice/seogeoaudit/gsc/callback" })
        {
            using var request = await client.GetAsync(url);
            Assert.True(request.Headers.CacheControl?.NoStore, url);
        }
        client.DefaultRequestHeaders.Authorization = null;
        Assert.True((await client.GetAsync(TestHost.Api + "/runs")).Headers.CacheControl?.NoStore);
    }

    [Fact]
    public void BoundsIncludeDefaultsAndRejectOverflow()
    {
        var validator = new SeoGeoAuditOptionsValidator();
        var input = new SeoGeoAuditOptions();
        Assert.True(validator.Validate(null, input).Succeeded);
        input.Engine.MaxPagesPerRun = 1000000;
        input.Engine.MaxDegreeOfParallelism = 16;
        input.Engine.AuditTimeoutMinutes = 720;
        input.Engine.CheckTimeoutMinutes = 60;
        input.Integrations.PageSpeedInsights.CacheHours = 0;
        input.Integrations.GoogleSearchConsole.ClientSecret = new string('a', 8192);
        Assert.True(validator.Validate(null, input).Succeeded);
        foreach (Action<SeoGeoAuditOptions> change in new Action<SeoGeoAuditOptions>[] {
            o => o.Engine.MaxDegreeOfParallelism = 17, o => o.Engine.MaxPagesPerRun = 1000001,
            o => o.Engine.CheckTimeoutMinutes = int.MaxValue, o => o.Engine.AuditTimeoutMinutes = int.MaxValue,
            o => o.Schedule.Cron = new string('9', 500), o => o.Schedule.Cron = "* * * *",
            o => o.Scope.ExcludePaths = [""], o => o.Scope.ExcludePaths = ["relative"],
            o => o.Thresholds.MaxImageSizeKb = int.MaxValue, o => o.Thresholds.MaxDomSize = -1,
            o => o.Integrations.PageSpeedInsights.CacheHours = int.MaxValue,
            o => o.Integrations.GoogleSearchConsole.ClientSecret = new string('x', 8193),
            o => o.Scope = null!
        })
        {
            var invalid = new SeoGeoAuditOptions();
            change(invalid);
            Assert.True(validator.Validate(null, invalid).Failed);
        }
    }
}
