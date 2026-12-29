using System.Net;
using System.Net.Http.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;
using Meresoft.Umbraco.SeoGeoAudit.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Umbraco.Cms.Core.Cache;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

public sealed class SettingsSyncTests
{
    private static SettingsCacheRefresher Refresher(TestHost host) => ActivatorUtilities.CreateInstance<SettingsCacheRefresher>(host.Services);

    private static TestHost Host() => new()
    {
        ServicesSetup = s => s.AddSingleton<FieldOverrides>()
            .AddSingleton<IPostConfigureOptions<SeoGeoAuditOptions>>(sp => sp.GetRequiredService<SettingsOverrides>())
    };

    [Fact]
    public async Task SavingSettingsNotifiesTheOtherServers()
    {
        await using var host = Host();
        using var client = host.CreateClient();
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync(TestHost.Api + "/settings", new SeoGeoAuditOptions())).StatusCode);
        host.Servers.Received(1).QueueRefreshAll(Arg.Any<ICacheRefresher>());
    }

    [Fact]
    public async Task AServerAppliesSettingsSavedByAnother()
    {
        await using var host = Host();
        using var client = host.CreateClient();
        var options = host.Services.GetRequiredService<IOptionsMonitor<SeoGeoAuditOptions>>();
        Assert.NotEqual(7, options.CurrentValue.Engine.MaxPagesPerRun);

        // The other server has the same database and the same Data Protection keys, but its own memory.
        await using var scope = host.Services.CreateAsyncScope();
        var other = new SettingsOverrides(host.Services.GetRequiredService<IDataProtectionProvider>(),
            new OptionsCache<SeoGeoAuditOptions>(), NullLogger<SettingsOverrides>.Instance);
        var saved = new SeoGeoAuditOptions();
        saved.Engine.MaxPagesPerRun = 7;
        await other.SaveAsync(scope.ServiceProvider.GetRequiredService<AuditDbContext>(), saved, 1, default);
        Assert.NotEqual(7, options.CurrentValue.Engine.MaxPagesPerRun);

        Refresher(host).RefreshAll();
        Assert.Equal(7, options.CurrentValue.Engine.MaxPagesPerRun);
    }

    [Fact]
    public async Task UnreadableSettingsDoNotStopOtherMessages()
    {
        await using var host = Host();
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        db.Add(new AuditSetting { Id = Guid.NewGuid(), Key = "SeoGeoAudit.RuntimeOptions", ValueJson = "not json" });
        await db.SaveChangesAsync();
        Refresher(host).RefreshAll();
        Assert.Contains(host.Messages, m => m.Contains("could not be loaded"));
    }
}
