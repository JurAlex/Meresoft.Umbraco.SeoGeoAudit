using System.Diagnostics;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Integration;
using Microsoft.EntityFrameworkCore;

/// <summary>Measures reports of two generated runs on SQL Server: export, comparison and grouping.</summary>
internal static class ReportProbe
{
    private const int Checks = 100;

    internal static async Task RunAsync(int rows, CancellationToken ct)
    {
        if (SqlServerDatabase.Server == null) throw new InvalidOperationException("Set SEOGEO_SQLSERVER to a disposable SQL Server");
        await using var database = await SqlServerDatabase.CreateAsync();
        var pages = rows / Checks;
        Guid before = Guid.NewGuid(), after = Guid.NewGuid();
        var watch = Stopwatch.StartNew();
        await SeedAsync(database.Connection, before, pages, 0);
        await SeedAsync(database.Connection, after, pages, 1);
        await SqlServerDatabase.ExecuteAsync(database.Connection, "UPDATE STATISTICS SeoGeoAuditRunCheckResults; UPDATE STATISTICS SeoGeoAuditResultScopes");
        Print("seed", rows * 2, watch, 0, 0, 0);

        await using var host = new TestHost { ConfigureDatabase = o => o.UseSqlServer(database.Connection) };
        using var client = host.CreateClient();
        client.Timeout = Timeout.InfiniteTimeSpan;
        var root = $"{TestHost.Api}/runs/{after}";
        await MeasureAsync("warm-up", client, root + "/results?pageSize=1", ct);
        foreach (var format in new[] { "csv", "json", "md" }) await MeasureAsync("export " + format, client, $"{root}/export?format={format}", ct);
        await MeasureAsync("diff", client, $"{root}/diff/{before}", ct);
        await MeasureAsync("diff last page", client, $"{root}/diff/{before}?page={pages * 10 / 200}", ct);
        await MeasureAsync("problems", client, root + "/problems", ct);
        await MeasureAsync("problem pages", client, root + "/results?checkId=check.000&status=Failed&documentType=type3&templateId=3&sort=url&pageSize=20", ct);
    }

    // Every tenth check fails. A finding holds from one to fifty elements.
    private static Task SeedAsync(string connection, Guid run, int pages, int shift) => SqlServerDatabase.ExecuteAsync(connection, $"""
        DECLARE @run uniqueidentifier = '{run}';
        INSERT INTO SeoGeoAuditRuns(Id,StartedAtUtc,FinishedAtUtc,Status,[Trigger],SiteId,TotalChecks,PassedChecks,FailedChecks,HealthScore)
        VALUES(@run,SYSUTCDATETIME(),SYSUTCDATETIME(),1,0,1,{pages * Checks},0,0,50);
        SELECT NEWID() Id, p.value Page, c.value CheckNo, IIF((p.value + c.value + {shift}) % 10 = 0, 1, 0) Failed
        INTO #rows FROM GENERATE_SERIES(1,{pages}) p CROSS JOIN GENERATE_SERIES(0,{Checks - 1}) c;
        INSERT INTO SeoGeoAuditRunCheckResults WITH (TABLOCK) (Id,AuditRunId,CheckId,Category,Severity,Status,Message,PageUrl,DocumentId,DetailsJson,DurationMs)
        SELECT Id,@run,CONCAT('check.',FORMAT(CheckNo,'000')),CheckNo % 7,CheckNo % 4,Failed,
            IIF(Failed=1,CONCAT('Image missing alt: /media/',Page,'/image.png on https://example.test/section/page-',Page),NULL),
            CONCAT('https://example.test/section/page-',Page),Page,
            IIF(Failed=1,CONCAT(N'{"{"}"violations":{"{"}"total":',1 + Page % 50,N',"complete":true,"items":[',
                REPLICATE(CAST(N'{"{"}"target":"/media/folder/image-name.png","note":"312 KB"{"}"},' AS nvarchar(max)), Page % 50),
                N'{"{"}"target":"/media/last.png","note":null{"}"}]{"}}"}'),NULL),1
        FROM #rows ORDER BY Id;
        INSERT INTO SeoGeoAuditResultScopes WITH (TABLOCK) (ResultId,RunId,SiteId,Culture,Profile,DocumentType,TemplateId)
        SELECT Id,@run,1,'en-US','default',CONCAT('type',Page % 30),Page % 30 FROM #rows ORDER BY Id;
        """);

    private static async Task MeasureAsync(string name, HttpClient client, string path, CancellationToken ct)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        var baseline = GC.GetTotalMemory(true);
        long heap = baseline;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var sampling = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                heap = Math.Max(heap, GC.GetTotalMemory(false));
                await Task.Delay(20, CancellationToken.None);
            }
        }, ct);
        var watch = Stopwatch.StartNew();
        using var response = await client.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        await using var body = await response.Content.ReadAsStreamAsync(ct);
        var first = 0d;
        long bytes = 0;
        var buffer = new byte[64 * 1024];
        for (int read; (read = await body.ReadAsync(buffer, ct)) > 0; bytes += read)
            if (bytes == 0) first = watch.Elapsed.TotalSeconds;
        watch.Stop();
        await stop.CancelAsync();
        await sampling;
        Print(name, 0, watch, first, bytes, heap - baseline);
    }

    private static void Print(string step, int rows, Stopwatch watch, double first, long bytes, long heap) =>
        Console.WriteLine(JsonSerializer.Serialize(new { step, rows, seconds = Math.Round(watch.Elapsed.TotalSeconds, 2),
            firstByte = Math.Round(first, 2), megabytes = Math.Round(bytes / 1048576d, 1), heapGrowthMb = Math.Round(heap / 1048576d, 1) }));
}
