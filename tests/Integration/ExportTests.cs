using System.Net;
using System.Text;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Reporting;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Meresoft.Umbraco.SeoGeoAudit.Integration;

public sealed class ExportTests
{
    internal static async Task<Guid> SeedAsync(AuditDbContext db, int rows)
    {
        var id = Guid.NewGuid();
        db.Add(new AuditRun { Id = id, Status = AuditRunStatus.Completed, SiteId = 1, HealthScore = 50, TotalChecks = rows });
        for (var i = 0; i < rows; i++)
        {
            var row = new AuditRunCheckResult
            {
                Id = Guid.NewGuid(), AuditRunId = id, DocumentId = i, PageUrl = $"https://site.test/{i}",
                CheckId = i % 2 == 0 ? "onpage.title.exists" : "onpage.lang.attribute", Category = AuditCategory.OnPage,
                Severity = (AuditSeverity)(i % 4), Status = i % 5 == 0 ? AuditStatus.Error : AuditStatus.Failed,
                Message = $"Message {i} \"quoted\", é", DetailsJson = """{"legacy":1}"""
            };
            db.Add(row);
            // Every tenth row has no recorded site, as in the oldest reports.
            if (i % 10 != 0) db.Add(new ResultScope(row.Id, id, 1, "en-US") { EditorField = i % 4 == 0 ? "metaTitle" : null, Profile = "Default" });
        }
        await db.SaveChangesAsync();
        return id;
    }

    [Theory]
    [InlineData("csv", "text/csv")]
    [InlineData("json", "application/json")]
    [InlineData("md", "text/markdown")]
    public async Task ResponseIsSentInPartsAsAnAttachment(string format, string type)
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var id = await SeedAsync(scope.ServiceProvider.GetRequiredService<AuditDbContext>(), 2000);

        using var response = await client.GetAsync($"{TestHost.Api}/runs/{id}/export?format={format}", HttpCompletionOption.ResponseHeadersRead);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(type, response.Content.Headers.ContentType!.MediaType);
        Assert.Equal("utf-8", response.Content.Headers.ContentType.CharSet);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal($"audit-{id}.{format}", response.Content.Headers.ContentDisposition.FileName);
        Assert.Null(response.Content.Headers.ContentLength);
        Assert.True(response.Headers.TransferEncodingChunked);
        var text = await response.Content.ReadAsStringAsync();
        Assert.Equal(2000, System.Text.RegularExpressions.Regex.Count(text, @"Message \d"));
    }

    [Fact]
    public async Task JsonKeepsItsShapeAndOrder()
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        var id = await SeedAsync(db, 40);

        var report = await client.GetFromJsonAsync<JsonElement>($"{TestHost.Api}/runs/{id}/export?format=json");

        Assert.Equal(["run", "results", "contexts", "configurationNote", "scoreVersion", "metrics"], report.EnumerateObject().Select(p => p.Name));
        Assert.Equal(id, report.GetProperty("run").GetProperty("Id").GetGuid());
        var rows = report.GetProperty("results").EnumerateArray().ToArray();
        Assert.Equal(["Id", "AuditRunId", "CheckId", "Category", "Severity", "Status", "OriginalStatus", "Message", "PageUrl", "DocumentId",
            "DetailsJson", "DurationMs", "priority", "resolutionTarget"], rows[0].EnumerateObject().Select(p => p.Name));
        var keys = rows.Select(r => (r.GetProperty("Severity").GetInt32(), r.GetProperty("CheckId").GetString())).ToArray();
        Assert.Equal(keys.OrderBy(k => k.Item1).ThenBy(k => k.Item2, StringComparer.Ordinal), keys);
        Assert.Equal(36, report.GetProperty("contexts").EnumerateObject().Count());
        var scoped = report.GetProperty("contexts").EnumerateObject().First();
        Assert.Equal(scoped.Name, scoped.Value.GetProperty("ResultId").GetString());
        Assert.Equal(1, report.GetProperty("scoreVersion").GetInt32());
        Assert.Equal(JsonValueKind.Null, report.GetProperty("metrics").ValueKind);
    }

    [Fact]
    public async Task ReportsListTheViolations()
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        var id = Guid.NewGuid();
        db.Add(new AuditRun { Id = id, Status = AuditRunStatus.Completed, TotalChecks = 2 });
        void Add(string details) => db.Add(new AuditRunCheckResult { Id = Guid.NewGuid(), AuditRunId = id, CheckId = "perf.images.oversized",
            Severity = AuditSeverity.Warning, Status = AuditStatus.Failed, Message = "Images", DetailsJson = details });
        Add("""{"violations":{"total":60,"complete":false,"items":[{"target":"/a|b.png","note":"312 KB"},{"target":"/c,d.png","note":null}]}}""");
        Add("""{"mobile":{}}""");
        await db.SaveChangesAsync();

        var csv = (await client.GetStringAsync($"{TestHost.Api}/runs/{id}/export")).Split("\r\n");
        Assert.EndsWith(",Profile,ViolationCount,Violations", csv[0]);
        Assert.Contains(csv, line => line.EndsWith(",60,\"/a|b.png (312 KB) | /c,d.png\""));
        Assert.Contains(csv, line => line.StartsWith("perf") && line.EndsWith(",,"));
        var markdown = await client.GetStringAsync($"{TestHost.Api}/runs/{id}/export?format=md");
        Assert.Contains("| Message | Violations |", markdown);
        Assert.Contains("| Images | 60+: /a\\|b.png (312 KB); /c,d.png |", markdown);
        Assert.Contains("| Images |  |", markdown);
    }

    [Fact]
    public async Task RetiredChecksDoNotExposeStoredText()
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        var id = Guid.NewGuid();
        db.Add(new AuditRun { Id = id, Status = AuditRunStatus.Completed });
        db.Add(new AuditRunCheckResult { Id = Guid.NewGuid(), AuditRunId = id, CheckId = "geo.ai-visibility.chatgpt",
            Status = AuditStatus.Failed, Message = "provider text", DetailsJson = "{\"a\":\"provider text\"}" });
        await db.SaveChangesAsync();
        foreach (var format in new[] { "csv", "json", "md" })
        {
            var text = await client.GetStringAsync($"{TestHost.Api}/runs/{id}/export?format={format}");
            Assert.Contains("geo.ai-visibility.chatgpt", text);
            Assert.DoesNotContain("provider text", text);
        }
    }

    [Fact]
    public async Task FailureAfterTheFirstPartBreaksTheDownload()
    {
        await using var host = new TestHost { ServicesSetup = s => s.AddScoped<IReportingService, BrokenReport>() };
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var id = await SeedAsync(scope.ServiceProvider.GetRequiredService<AuditDbContext>(), 1);
        using var response = await client.GetAsync($"{TestHost.Api}/runs/{id}/export", HttpCompletionOption.ResponseHeadersRead);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await Assert.ThrowsAnyAsync<Exception>(() => response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(ExportFormat.Csv)]
    [InlineData(ExportFormat.Json)]
    [InlineData(ExportFormat.Markdown)]
    public async Task ReportIsWrittenAsynchronouslyInBoundedParts(ExportFormat format)
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var id = await SeedAsync(scope.ServiceProvider.GetRequiredService<AuditDbContext>(), 3000);
        var parts = new Parts();
        await scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>().ExportAsync(id, format, parts);
        Assert.True(parts.Sizes.Count > 3, $"{parts.Sizes.Count} parts");
        Assert.True(parts.Sizes.Max() < 128 * 1024, $"{parts.Sizes.Max()} bytes in one part");
    }

    [Fact]
    public async Task MissingRunIsReportedBeforeAnythingIsWritten()
    {
        await using var host = new TestHost();
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();
        var parts = new Parts();
        await Assert.ThrowsAsync<KeyNotFoundException>(() => scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>()
            .ExportAsync(Guid.NewGuid(), ExportFormat.Json, parts));
        Assert.Empty(parts.Sizes);
    }

    [SqlServerFact]
    public async Task NoConnectionIsHeldWhileThePartIsSent()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await using var db = database.Context();
        var id = await SeedAsync(db, 3000);
        var states = new List<System.Data.ConnectionState>();
        var parts = new Parts { OnWrite = () => states.Add(db.Database.GetDbConnection().State) };
        var service = new ReportingService(new Data.Repositories.AuditRunRepository(db, new(), new(), TimeProvider.System), db);
        foreach (var format in Enum.GetValues<ExportFormat>()) await service.ExportAsync(id, format, parts, default);
        Assert.True(states.Count > 9);
        Assert.All(states, state => Assert.Equal(System.Data.ConnectionState.Closed, state));
    }

    private sealed class BrokenReport : IReportingService
    {
        public async Task ExportAsync(Guid runId, ExportFormat format, Stream destination, CancellationToken ct)
        {
            await destination.WriteAsync(new byte[100_000], ct);
            await destination.FlushAsync(ct);
            throw new InvalidOperationException("database went away");
        }

        public Task<string> BuildMarkdownAsync(Guid runId, CancellationToken ct) => throw new NotSupportedException();
    }

    /// <summary>Rejects synchronous writes, as Kestrel does.</summary>
    internal sealed class Parts : Stream
    {
        public List<int> Sizes { get; } = [];
        public Action? OnWrite { get; init; }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => throw new InvalidOperationException("Synchronous flush");
        public override Task FlushAsync(CancellationToken ct) => Task.CompletedTask;
        public override void Write(byte[] buffer, int offset, int count) => throw new InvalidOperationException("Synchronous write");
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
        {
            Sizes.Add(buffer.Length);
            OnWrite?.Invoke();
            return ValueTask.CompletedTask;
        }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct) =>
            WriteAsync(buffer.AsMemory(offset, count), ct).AsTask();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}

internal static class ExportText
{
    internal static async Task<string> ExportTextAsync(this ISeoGeoAuditService service, Guid run, ExportFormat format)
    {
        using var output = new MemoryStream();
        await service.ExportAsync(run, format, output);
        return Encoding.UTF8.GetString(output.ToArray());
    }
}
