using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Meresoft.Umbraco.SeoGeoAudit.Integration;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;

if (args is ["--probe-cache-sequential"])
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    await CacheProbe.SequentialAsync(timeout.Token);
    return;
}

if (args is ["--probe-cache"])
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    await CacheProbe.RunAsync(false, timeout.Token);
    await CacheProbe.RunAsync(true, timeout.Token);
    return;
}

if (args is ["--page-audit", var urls, var weight, var text])
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(20));
    await PageAuditProbe.RunAsync(int.Parse(urls), int.Parse(weight), int.Parse(text), timeout.Token);
    return;
}

if (args is ["--full-audit", var whole] && int.TryParse(whole, out var wholePages) && wholePages > 0)
{
    using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(70));
    await FullAuditProbe.RunAsync(wholePages, limit.Token);
    return;
}

if (args is ["--report-rows", var amount] && int.TryParse(amount, out var reportRows) && reportRows >= 1000)
{
    using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(30));
    await ReportProbe.RunAsync(reportRows, limit.Token);
    return;
}

var full = args is ["--scenario", "full", "--pages", _];
if (full) args = args[2..];
if (args is not ["--pages", var size] || !int.TryParse(size, out var pages) || pages is not (100 or 1000 or 10000))
    throw new ArgumentException("Expected --pages 100, 1000 or 10000, --full-audit N or --report-rows N");
using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(30));
var ct = deadline.Token;
await using var sql = new SqliteConnection(full ? "Data Source=" : "Data Source=:memory:");
await sql.OpenAsync(ct);
var calls = new ConcurrentDictionary<string,int>();
var times = new ConcurrentBag<double>();
int commands = 0, active = 0, peak = 0;
using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
bool stopping = false;
await using var host = new TestHost
{
    PageCount = pages, HasTitle = true,
    ServicesSetup = services =>
    {
        if (!full) return;
        services.Configure<Meresoft.Umbraco.SeoGeoAudit.Configuration.ProfileOptions>(p => p.DocumentTypes["landing"] = "contact");
        services.AddHttpClient("SeoGeoAudit").ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
    },
    ConfigureDatabase = builder => builder.UseSqlite(sql).LogTo(_ => Interlocked.Increment(ref commands),
        new[] { RelationalEventId.CommandExecuted }),
    OptionsSetup = options =>
    {
        options.Engine.MaxDegreeOfParallelism = 4;
        options.Engine.MaxPagesPerRun = pages;
        if (full) options.Engine.CheckTimeoutMinutes = 20;
        options.Integrations.PageSpeedInsights.Enabled = true;
        options.Integrations.PageSpeedInsights.MaxPagesPerRun = 5;
    },
    ObserveRequest = async (context,next) =>
    {
        var path = context.Request.Path.Value!;
        var start = Stopwatch.GetTimestamp();
        var count = Interlocked.Increment(ref active);
        lock (calls) peak = Math.Max(peak, count);
        calls.AddOrUpdate(path,1,(_,n) => n+1);
        if (int.TryParse(path.AsSpan(1),out var id) && id % 1000 == 0)
            Console.WriteLine($"Serving page {id}/{pages}");
        try
        {
            if (stopping) await cancel.CancelAsync();
            if (full && await FullFixture.ServeAsync(context, path, ct)) return;
            await next(context);
        }
        finally
        {
            if (int.TryParse(path.AsSpan(1),out _)) times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            Interlocked.Decrement(ref active);
        }
    }
};
using var client = host.CreateClient();
Require(client.BaseAddress!.IsLoopback, "Loopback only");
await using var setup = host.Services.CreateAsyncScope();
var db = setup.ServiceProvider.GetRequiredService<AuditDbContext>();
var ddl = db.Database.GenerateCreateScript().Replace("nvarchar(max)", "TEXT");
await db.Database.ExecuteSqlRawAsync(ddl,ct);
string[] checks = ["tech.sitemap.exists","tech.sitemap.valid","onpage.title.exists","onpage.h1.exists","perf.lcp"];
var options = new AuditOptions { Full = true, IncludePerformance = true, IncludeGeo = full, OnlyChecks = full ? null : checks };
var catalog = setup.ServiceProvider.GetRequiredService<IAuditCheckRegistry>().GetAll().Select(c => c.Id).ToHashSet();
var failures = new List<string>();
foreach (var mode in new[] {"cold","warm"})
{
    await using var scope = host.Services.CreateAsyncScope();
    var service = scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>();
    calls.Clear();
    times.Clear();
    host.PsiCalls.Clear();
    commands = peak = 0;
    using var process = Process.GetCurrentProcess();
    using var sampling = CancellationTokenSource.CreateLinkedTokenSource(ct);
    long highWater = process.WorkingSet64;
    async Task SampleAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(50));
        try
        {
            while (await timer.WaitForNextTickAsync(sampling.Token))
            {
                process.Refresh();
                highWater = Math.Max(highWater, process.WorkingSet64);
            }
        }
        catch (OperationCanceledException) when (sampling.IsCancellationRequested) { }
    }
    var samples = SampleAsync();
    var watch = Stopwatch.StartNew();
    var run = await service.RunAsync(options,ct);
    watch.Stop();
    await sampling.CancelAsync();
    await samples;
    Require(highWater > 0, "RSS unavailable");
    var queries = commands;
    if (full)
    {
        var p95Full = times.Order().ElementAt((int)Math.Ceiling(times.Count * .95) - 1);
        await FullFixture.VerifyAsync(db, run, pages, catalog, calls, mode, watch.Elapsed.TotalSeconds,
            p95Full, highWater, peak, queries, ct);
        continue;
    }
    var rows = await db.AuditRunCheckResults.AsNoTracking().Where(r => r.AuditRunId == run.Id).ToListAsync(ct);
    var expected = checks.SelectMany((key,i) => Enumerable.Range(1,i < 2 ? 1 : pages)
        .Select(id => (key, i < 2 ? (int?)null : id))).ToHashSet();
    Require(run.Status == AuditRunStatus.Completed && run.ErrorMessage == null && run.TotalChecks == expected.Count &&
        rows.Count == expected.Count, "Incomplete audit");
    foreach (var row in rows)
    {
        Require(expected.Remove((row.CheckId,row.DocumentId)), "Duplicate or unexpected result");
        var skipped = row.CheckId == "perf.lcp" && row.DocumentId > 5;
        Require(row.Status == (skipped ? AuditStatus.Skipped : AuditStatus.Passed), $"Unexpected {row.CheckId}: {row.Status}");
    }
    await using var verify = sql.CreateCommand();
    verify.CommandText = """
        SELECT COUNT(*) FROM SeoGeoAuditResultScopes s JOIN SeoGeoAuditRunCheckResults r
        ON s.ResultId=r.Id AND s.RunId=r.AuditRunId WHERE s.RunId=$run AND s.Culture='en-US' AND s.SiteId=1
        """;
    verify.Parameters.AddWithValue("$run",run.Id);
    Require(Convert.ToInt32(await verify.ExecuteScalarAsync(ct)) == rows.Count, "Scope mismatch");
    // Collect both measurements even if request accounting fails on the first pass.
    void Check(bool ok, string issue)
    {
        if (ok) return;
        failures.Add($"{mode}: {issue}");
        Console.Error.WriteLine(failures[^1]);
    }
    Check(queries > 0, "No SQL commands captured");
    Check(peak <= 4, $"Peak HTTP concurrency {peak}");
    // Every page, the sitemap and robots.txt, which decides whether the site is closed to search.
    Check(calls.Count == pages + 2, $"Unexpected distinct resource count {calls.Count}");
    var map = calls.GetValueOrDefault("/sitemap.xml");
    Check(map == 1, $"Sitemap requested {map} times");
    var unexpected = Enumerable.Range(1,pages).Where(id => calls.GetValueOrDefault("/"+id)!=1).ToArray();
    Check(unexpected.Length == 0, $"{unexpected.Length} page request counts differ from one: " +
        string.Join(", ",unexpected.Take(20).Select(id => $"/{id}={calls.GetValueOrDefault("/"+id)}")));
    Require(host.PsiCalls.Count==10 && host.PsiCalls.Count(x=>x=="mobile")==5, "PSI limit");
    using var report = new MemoryStream();
    await service.ExportAsync(run.Id,ExportFormat.Json,report,ct);
    var p95 = times.Order().ElementAt((int)Math.Ceiling(times.Count*.95)-1);
    Console.WriteLine(JsonSerializer.Serialize(new {pages,mode,seconds=watch.Elapsed.TotalSeconds,p95,
        peakBytes=highWater,peak,queries,bytes=report.Length,
        results=rows.Count, errors=rows.Count(r=>r.Status==AuditStatus.Error),http=calls.Values.Sum(),map}));
}

var runner = setup.ServiceProvider.GetRequiredService<ISeoGeoAuditService>();
var settings = setup.ServiceProvider.GetRequiredService<IOptions<SeoGeoAuditOptions>>();
settings.Value.Engine.MaxPagesPerRun = 2;
var probe = new AuditOptions { Full=true, OnlyChecks=["onpage.title.exists"] };
var limited = await runner.RunAsync(probe,ct);
Require(limited.TotalChecks==2 && limited.ErrorMessage?.StartsWith("Truncated:") == true, "Page limit");
stopping = true;
try { await runner.RunAsync(probe,cancel.Token); throw new InvalidOperationException("Cancellation lost"); }
catch (OperationCanceledException) when (cancel.IsCancellationRequested && !ct.IsCancellationRequested) { }
Require(await db.AuditRuns.AsNoTracking().CountAsync(r=>r.Status==AuditRunStatus.Cancelled,ct)==1,"Cancellation state");
db.AuditRuns.Add(new AuditRun {Id=Guid.NewGuid(),StartedAtUtc=DateTime.UtcNow.AddDays(-1),Status=AuditRunStatus.Running});
await db.SaveChangesAsync(ct);
var clock = new FutureClock();
var recovery = new AuditRecoveryService(db,clock);
Require(await recovery.RecoverAsync(ct)==1 && await recovery.RecoverAsync(ct)==0,"Recovery");
await new AuditRetentionService(db,settings,clock).CleanAsync(ct);
Require(!await db.AuditRunCheckResults.AnyAsync(ct) && !await db.AuditSnapshots.AnyAsync(ct) &&
    await db.AuditRuns.CountAsync(ct)==1 && await db.AuditRuns.AnyAsync(r=>r.Status==AuditRunStatus.Failed,ct),"Retention");
Console.WriteLine("Limits, cancellation, recovery and retention passed.");
if (failures.Count > 0)
{
    Console.Error.WriteLine("Load invariants failed.");
    Environment.ExitCode = 1;
}

static void Require(bool ok,string message)
{
    if (!ok) throw new InvalidOperationException(message);
}

sealed class FutureClock : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow.AddYears(2);
}
