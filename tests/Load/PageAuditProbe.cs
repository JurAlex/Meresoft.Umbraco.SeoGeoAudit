using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Integration;

/// <summary>Times one page audit against a loopback site with a large sitemap and prints where the time goes.</summary>
internal static class PageAuditProbe
{
    internal static async Task RunAsync(int pages, int kilobytes, int words, CancellationToken ct)
    {
        var calls = new ConcurrentDictionary<string, int>();
        int active = 0, peak = 0;
        var starts = new ConcurrentBag<long>();
        await using var host = new TestHost
        {
            PageCount = pages, HasTitle = true,
            ObserveRequest = async (context, next) =>
            {
                starts.Add(Stopwatch.GetTimestamp());
                var now = Interlocked.Increment(ref active);
                lock (calls) peak = Math.Max(peak, now);
                calls.AddOrUpdate($"{context.Request.Method} {context.Request.Path}", 1, (_, n) => n + 1);
                try
                {
                    if (!int.TryParse(context.Request.Path.Value.AsSpan(1), out var id)) { await next(context); return; }
                    // The copied production site answers in about 10 ms.
                    await Task.Delay(10, context.RequestAborted);
                    context.Response.ContentType = "text/html";
                    if (HttpMethods.IsGet(context.Request.Method)) await context.Response.WriteAsync(Html(id, kilobytes, words));
                }
                finally { Interlocked.Decrement(ref active); }
            }
        };
        using var client = host.CreateClient();
        if (!client.BaseAddress!.IsLoopback) throw new InvalidOperationException("Loopback only");
        await using var scope = host.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>();
        var allocated = GC.GetTotalAllocatedBytes();
        var watch = Stopwatch.StartNew();
        var result = await service.AuditPageAsync(1, "en-US", ct);
        watch.Stop();

        int Count(string method) => calls.Where(c => c.Key.StartsWith(method, StringComparison.Ordinal)).Sum(c => c.Value);
        var order = starts.Order().ToArray();
        // Outcomes identify a behavior change. Addresses differ between runs only by port.
        var outcomes = string.Join('\n', result.Results.Select(r => $"{r.CheckId} {r.Status} {r.Message} {r.DetailsJson}"))
            .Replace(client.BaseAddress.GetLeftPart(UriPartial.Authority), "");
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            pages, kilobytes, words, seconds = Math.Round(watch.Elapsed.TotalSeconds, 1),
            http = calls.Values.Sum(), get = Count("GET"), head = Count("HEAD"),
            mostRequested = calls.Values.Max(), peak,
            startsPerSecond = Math.Round((order.Length - 1) / Stopwatch.GetElapsedTime(order[0], order[^1]).TotalSeconds, 1),
            allocatedMiB = (GC.GetTotalAllocatedBytes() - allocated) >> 20,
            results = result.Results.Count, errors = result.Results.Count(r => r.Status == AuditStatus.Error),
            result.HealthScore, outcomes = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(outcomes)))[..12]
        }));
        foreach (var row in result.Results.Where(r => r.DurationMs >= 500).OrderByDescending(r => r.DurationMs))
            Console.WriteLine($"{row.DurationMs,8} ms  {row.CheckId}  {row.Status}  {row.Message}");
    }

    // Unique text and a fixed amount of markup, as on a page with a shared layout.
    private static string Html(int id, int kilobytes, int words)
    {
        var text = string.Join(' ', Enumerable.Range(0, words).Select(i => $"w{id}x{i}"));
        var html = $"<!doctype html><html lang='en'><head><title>Page {id}</title><meta name='description' content='About page {id}'></head>" +
            $"<body><h1>Page {id}</h1><main><p>{text}</p></main></body></html>";
        var padding = kilobytes * 1024 - html.Length;
        return padding > 0 ? html + $"<!--{new string('x', padding)}-->" : html;
    }
}
