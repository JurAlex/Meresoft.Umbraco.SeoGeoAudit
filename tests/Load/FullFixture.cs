using System.Collections.Concurrent;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.EntityFrameworkCore;

/// <summary>One site, one contact profile, a shared broken link and a large menu on the home page.</summary>
internal static class FullFixture
{
    internal static async Task<bool> ServeAsync(HttpContext context, string path, CancellationToken ct)
    {
        if (path == "/gone") { context.Response.StatusCode = 404; return true; }
        if (path == "/moved") { context.Response.Redirect("/2"); return true; }
        if (!int.TryParse(path.AsSpan(1), out var id)) return false;
        context.Response.ContentType = "text/html";
        if (HttpMethods.IsHead(context.Request.Method)) return true;
        var menu = id == 1 ? string.Concat(Enumerable.Range(0, 500).Select(i => $"<a href='/moved#{i}'>Menu {i}</a>")) : "";
        await context.Response.WriteAsync($"""
            <html lang="en"><head><title>Page {id}</title><link rel="canonical" href="/{id}"></head>
            <body><h1>Page {id}</h1><nav>{menu}</nav><a href="/gone">Removed</a>
            <a href="/gone#more">More</a><a href="/moved">Moved</a></body></html>
            """, ct);
        return true;
    }

    internal static async Task VerifyAsync(AuditDbContext db, AuditRun run, int pages, HashSet<string> catalog,
        ConcurrentDictionary<string,int> calls, string mode, double seconds, double p95, long peakBytes,
        int peak, int queries, CancellationToken ct)
    {
        var rows = db.AuditRunCheckResults.AsNoTracking().Where(r => r.AuditRunId == run.Id);
        var groups = await rows.GroupBy(r => new { r.CheckId, r.Status })
            .Select(g => new { g.Key.CheckId, g.Key.Status, Count = g.Count() }).ToListAsync(ct);
        int Count(string id, AuditStatus status) => groups.SingleOrDefault(g => g.CheckId == id && g.Status == status)?.Count ?? 0;
        var results = groups.Sum(g => g.Count);
        var errors = groups.Where(g => g.Status == AuditStatus.Error).ToArray();
        var http = calls.Values.Sum();
        var missingReasons = await rows.CountAsync(r => (r.Status == AuditStatus.NotApplicable || r.Status == AuditStatus.Skipped)
            && (r.Message == null || r.Message == ""), ct);
        Console.WriteLine(JsonSerializer.Serialize(new { pages, mode, seconds, p95, peakBytes, peak, queries,
            results, http, errors, missingReasons, run.HealthScore, run.FailedChecks,
            statuses = groups.GroupBy(g => g.Status).ToDictionary(g => g.Key.ToString(), g => g.Sum(x => x.Count)),
            gone = calls.GetValueOrDefault("/gone"), moved = calls.GetValueOrDefault("/moved") }));
        if (errors.Length > 0)
            foreach (var row in await rows.Where(r => r.Status == AuditStatus.Error).Take(5).ToListAsync(ct))
                Console.WriteLine($"{row.CheckId}: {row.Message}");
        if (run.Status != AuditRunStatus.Completed || run.ErrorMessage != null || results != pages * 75 + 24 ||
            catalog.Count != 99 || !catalog.SetEquals(groups.Select(g => g.CheckId)) || errors.Length != 0 || missingReasons != 0)
            throw new InvalidOperationException("Incomplete catalog, unexplained skip or execution error");
        if (Count("onpage.title.exists", AuditStatus.Passed) != pages || Count("onpage.h1.exists", AuditStatus.Passed) != pages ||
            Count("onpage.links.broken-internal", AuditStatus.Failed) != pages ||
            Count("content.thin", AuditStatus.NotApplicable) != pages || Count("tech.http.page-status", AuditStatus.Passed) != pages)
            throw new InvalidOperationException("Unexpected fixture findings");
        if (queries < 1 || peak > 4 || http > pages * 5 + 30 || calls.GetValueOrDefault("/gone") != 2 ||
            calls.GetValueOrDefault("/moved") != 1)
            throw new InvalidOperationException("Request budget exceeded or links not shared");
    }
}
