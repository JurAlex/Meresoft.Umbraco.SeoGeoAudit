using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Integration;
using Microsoft.EntityFrameworkCore;

/// <summary>Runs a whole-site audit with every check on SQL Server and prints time, memory, requests and slow checks.</summary>
internal static class FullAuditProbe
{
    internal static async Task RunAsync(int pages, CancellationToken ct)
    {
        if (SqlServerDatabase.Server == null) throw new InvalidOperationException("Set SEOGEO_SQLSERVER to a disposable SQL Server");
        await using var database = await SqlServerDatabase.CreateAsync();
        var calls = new ConcurrentDictionary<string, int>();
        int active = 0, peak = 0;
        await using var host = new TestHost
        {
            PageCount = pages, HasTitle = true,
            ConfigureDatabase = o => o.UseSqlServer(database.Connection),
            OptionsSetup = o => o.Engine.MaxPagesPerRun = pages,
            ObserveRequest = async (context, next) =>
            {
                var now = Interlocked.Increment(ref active);
                lock (calls) peak = Math.Max(peak, now);
                calls.AddOrUpdate($"{context.Request.Method} {context.Request.Path}", 1, (_, n) => n + 1);
                try
                {
                    if (!int.TryParse(context.Request.Path.Value.AsSpan(1), out var id)) { await next(context); return; }
                    await Task.Delay(10, context.RequestAborted);
                    context.Response.ContentType = "text/html";
                    if (HttpMethods.IsGet(context.Request.Method)) await context.Response.WriteAsync(Html(id, pages));
                }
                finally { Interlocked.Decrement(ref active); }
            }
        };
        using var client = host.CreateClient();
        if (!client.BaseAddress!.IsLoopback) throw new InvalidOperationException("Loopback only");
        await using var scope = host.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>();
        using var process = Process.GetCurrentProcess();
        var before = process.WorkingSet64;
        long highWater = before;
        var watch = Stopwatch.StartNew();
        var audit = service.RunAsync(new AuditOptions { Full = true, IncludePerformance = true }, ct);
        var next = TimeSpan.FromSeconds(30);
        while (await Task.WhenAny(audit, Task.Delay(100, ct)) != audit)
        {
            ct.ThrowIfCancellationRequested();
            process.Refresh();
            highWater = Math.Max(highWater, process.WorkingSet64);
            if (watch.Elapsed < next) continue;
            Console.WriteLine($"{watch.Elapsed:mm\\:ss} requests {calls.Values.Sum()}, memory {process.WorkingSet64 >> 20} MiB");
            next += TimeSpan.FromSeconds(30);
        }
        var run = await audit;
        watch.Stop();

        await using var db = database.Context();
        var rows = db.AuditRunCheckResults.AsNoTracking().Where(r => r.AuditRunId == run.Id);
        var results = await rows.CountAsync(ct);
        var distinct = await rows.Select(r => new { r.CheckId, r.DocumentId, r.PageUrl }).Distinct().CountAsync(ct);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            pages, status = run.Status.ToString(), run.ErrorMessage, seconds = Math.Round(watch.Elapsed.TotalSeconds, 1),
            startMiB = before >> 20, peakMiB = highWater >> 20, http = calls.Values.Sum(), mostRequested = calls.Values.Max(), peak,
            results, duplicates = results - distinct, checks = await rows.Select(r => r.CheckId).Distinct().CountAsync(ct),
            errors = await rows.CountAsync(r => r.Status == AuditStatus.Error, ct), run.HealthScore
        }));
        foreach (var error in await rows.Where(r => r.Status == AuditStatus.Error).GroupBy(r => new { r.CheckId, r.Message })
                     .Select(g => new { g.Key.CheckId, g.Key.Message, Count = g.Count() }).ToListAsync(ct))
            Console.WriteLine($"error {error.Count,6}  {error.CheckId}  {error.Message}");
        foreach (var slow in await rows.GroupBy(r => r.CheckId).Select(g => new { g.Key, Total = g.Sum(r => r.DurationMs), Max = g.Max(r => r.DurationMs) })
                     .OrderByDescending(g => g.Total).Take(8).ToListAsync(ct))
            Console.WriteLine($"{slow.Total,9} ms total, {slow.Max,7} ms longest  {slow.Key}");
        if (run.Status != AuditRunStatus.Completed || run.ErrorMessage != null || results != distinct || peak > 4) Environment.ExitCode = 1;
    }

    // Unique text, a shared layout and links to neighbouring pages.
    private static string Html(int id, int pages)
    {
        var text = string.Join(' ', Enumerable.Range(0, 200).Select(i => $"w{id}x{i}"));
        var links = string.Concat(Enumerable.Range(1, 5).Select(i => $"<a href='/{(id + i - 1) % pages + 1}'>Page {(id + i - 1) % pages + 1}</a> "));
        return $"<!doctype html><html lang='en'><head><title>Page {id}</title><meta name='description' content='About page {id}'></head>" +
            $"<body><h1>Page {id}</h1><nav>{links}</nav><main><p>{text}</p></main><!--{new string('x', 38 * 1024)}--></body></html>";
    }
}
