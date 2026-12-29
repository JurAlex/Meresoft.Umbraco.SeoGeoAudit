using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.EntityFrameworkCore;

namespace Meresoft.Umbraco.SeoGeoAudit.Reporting;

/// <summary>Writes audit data as UTF-8 CSV, JSON or Markdown without loading the whole run.</summary>
public sealed class ReportingService(IAuditRunRepository runs, AuditDbContext db) : IReportingService
{
    private const int PartSize = 32 * 1024;

    private sealed record Row(AuditRunCheckResult Result, ResultScope? Scope);

    public async Task ExportAsync(Guid runId, ExportFormat format, Stream destination, CancellationToken ct)
    {
        var run = await runs.GetAsync(runId, ct) ?? throw new KeyNotFoundException($"Audit run {runId} not found.");
        var metrics = await RunMetrics.GetAsync(db, runId, ct);
        // The timeout covers the whole read, including a slow download.
        if (db.Database.IsRelational()) db.Database.SetCommandTimeout(TimeSpan.FromMinutes(30));
        await (format switch
        {
            ExportFormat.Csv => CsvAsync(run, metrics, destination, ct),
            ExportFormat.Json => JsonAsync(run, metrics, destination, ct),
            ExportFormat.Markdown => MarkdownAsync(run, metrics, destination, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        });
    }

    public async Task<string> BuildMarkdownAsync(Guid runId, CancellationToken ct)
    {
        using var report = new MemoryStream();
        await ExportAsync(runId, ExportFormat.Markdown, report, ct);
        return Encoding.UTF8.GetString(report.GetBuffer(), 0, (int)report.Length);
    }

    private IAsyncEnumerable<Row> Read(IQueryable<AuditRunCheckResult> results) =>
        (from result in results.OrderBy(r => r.Severity).ThenBy(r => r.CheckId).ThenBy(r => r.Id)
         join scope in db.Set<ResultScope>().AsNoTracking() on result.Id equals scope.ResultId into scopes
         from scope in scopes.DefaultIfEmpty()
         select new Row(result, scope)).AsAsyncEnumerable();

    private IQueryable<AuditRunCheckResult> Results(Guid runId) =>
        db.AuditRunCheckResults.AsNoTracking().Where(r => r.AuditRunId == runId);

    // Text stored by retired checks may contain provider answers.
    private static string? Text(AuditRunCheckResult row, string? value) => CheckScopes.Retired(row.CheckId) ? null : value;

    private static async Task SendAsync(StringBuilder text, Stream destination, CancellationToken ct)
    {
        await destination.WriteAsync(Encoding.UTF8.GetBytes(text.ToString()), ct);
        text.Clear();
    }

    private async Task JsonAsync(AuditRun run, AuditMetrics? metrics, Stream destination, CancellationToken ct)
    {
        var buffer = new ArrayBufferWriter<byte>(PartSize * 2);
        await using var json = new Utf8JsonWriter(buffer);
        async ValueTask SendPartAsync(int limit)
        {
            if (json.BytesPending + buffer.WrittenCount < limit) return;
            json.Flush();
            await destination.WriteAsync(buffer.WrittenMemory, ct);
            buffer.ResetWrittenCount();
        }

        json.WriteStartObject();
        json.WritePropertyName("run");
        JsonSerializer.Serialize(json, run);
        json.WriteStartArray("results");
        await foreach (var (r, scope) in Read(Results(run.Id)).WithCancellation(ct))
        {
            JsonSerializer.Serialize(json, new
            {
                r.Id, r.AuditRunId, r.CheckId, r.Category, r.Severity, r.Status, Message = Text(r, r.Message), r.PageUrl, r.DocumentId,
                DetailsJson = Text(r, r.DetailsJson), r.DurationMs, priority = FindingClassification.Priority(r.Status, r.Severity),
                resolutionTarget = FindingClassification.Target(r, scope?.EditorField)
            });
            await SendPartAsync(PartSize);
        }
        json.WriteEndArray();
        json.WriteStartObject("contexts");
        await foreach (var scope in db.Set<ResultScope>().AsNoTracking().Where(s => s.RunId == run.Id).AsAsyncEnumerable().WithCancellation(ct))
        {
            json.WritePropertyName(scope.ResultId.ToString());
            JsonSerializer.Serialize(json, scope);
            await SendPartAsync(PartSize);
        }
        json.WriteEndObject();
        json.WriteNumber("scoreVersion", metrics?.Version ?? 1);
        json.WritePropertyName("metrics");
        JsonSerializer.Serialize(json, metrics);
        json.WriteEndObject();
        await SendPartAsync(0);
    }

    private async Task CsvAsync(AuditRun run, AuditMetrics? metrics, Stream destination, CancellationToken ct)
    {
        static string Cell(string? value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (value[0] is '\t' or '\r' or '\n' || value.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@')
                value = "'" + value;
            return value.IndexOfAny([',', '"', '\r', '\n']) < 0 ? value : "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        static string Value(Score? score) => score is { HasScore: true }
            ? score.HealthScore.ToString(CultureInfo.InvariantCulture) : "";

        var csv = new StringBuilder("CheckId,Category,Severity,Status,Message,PageUrl,DocumentId,DurationMs,SiteId,Culture,priority,resolutionTarget");
        if (metrics != null) csv.Append(",ScoreVersion,HealthScore,HasScore,Coverage,Skipped,Errors,SEO,GEO,CategoryScore");
        csv.Append(",Profile");
        if (metrics != null) csv.Append(",ScoreLimits");
        csv.Append("\r\n");
        await foreach (var (r, scope) in Read(Results(run.Id)).WithCancellation(ct))
        {
            csv.AppendJoin(',', Cell(r.CheckId), r.Category, r.Severity, r.Status,
                Cell(Text(r, r.Message)), Cell(r.PageUrl), r.DocumentId, r.DurationMs, scope?.SiteId, Cell(scope?.Culture),
                FindingClassification.Priority(r.Status, r.Severity), FindingClassification.Target(r, scope?.EditorField));
            if (metrics != null)
                csv.AppendJoin(',', "", metrics.Version, Value(metrics.Overall), metrics.Overall.HasScore,
                    metrics.Overall.Coverage.ToString(CultureInfo.InvariantCulture),
                    metrics.Overall.Skipped, metrics.Overall.Errors, Value(metrics.Seo), Value(metrics.Geo),
                    Value(metrics.Categories[r.Category.ToString()]));
            csv.Append(',').Append(Cell(scope?.Profile));
            if (metrics != null) csv.Append(',').AppendJoin(';', metrics.Blockers.Select(b => $"{b.SiteId}:{b.Reason}"));
            csv.Append("\r\n");
            if (csv.Length >= PartSize) await SendAsync(csv, destination, ct);
        }
        await SendAsync(csv, destination, ct);
    }

    private async Task MarkdownAsync(AuditRun run, AuditMetrics? metrics, Stream destination, CancellationToken ct)
    {
        static string Cell(string? value) => (value ?? "").Replace("\\", "\\\\").Replace("|", "\\|")
            .ReplaceLineEndings(" ").Replace("<", "&lt;").Replace(">", "&gt;");

        var report = new StringBuilder("# Audit report\n\n**Health score:** ")
            .Append(metrics?.Overall.HasScore == false || run.TotalChecks == 0 ? "No data" :
                run.HealthScore.ToString(CultureInfo.InvariantCulture))
            .Append(" (v").Append(metrics?.Version ?? 1).AppendLine(")");
        if (metrics != null)
        {
            static string Value(Score? score) => score is { HasScore: true } ? $"{score.HealthScore}%" : "No data";
            var score = metrics.Overall;
            report.AppendLine($"Coverage {score.Coverage}% · Skipped {score.Skipped} · Errors {score.Errors}");
            foreach (var blocker in metrics.Blockers)
                report.AppendLine($"> Site {blocker.SiteId}: {blocker.Text}. " + (metrics.Capped
                    ? $"The score is limited to {blocker.Cap}%." : $"The score of this site is limited to {blocker.Cap}%."));
            if (metrics.Blockers.Count > 0) report.AppendLine();
            report.AppendLine($"SEO {Value(metrics.Seo)} · GEO {Value(metrics.Geo)}");
            foreach (var category in metrics.Categories)
                report.AppendLine($"- {category.Key} {Value(category.Value)}");
        }

        var results = Results(run.Id);
        var failed = results.Where(r => r.Status == AuditStatus.Failed);
        var recommended = failed.Where(r => r.Severity == AuditSeverity.Recommendation);
        (string Name, bool Priorities, IQueryable<AuditRunCheckResult> Rows)[] sections =
        [
            ("Fix in Umbraco", true, failed.Fixes(db, run.Id, inUmbraco: true)),
            ("Developer", true, failed.Fixes(db, run.Id, inUmbraco: false)),
            ("Recommendations", false, recommended.Where(r => r.CheckId != CheckScopes.DiagnosticId)),
            ("CMS diagnostics", false, recommended.Where(r => r.CheckId == CheckScopes.DiagnosticId)),
            ("Check errors", false, results.Where(r => r.Status == AuditStatus.Error))
        ];
        foreach (var (name, priorities, rows) in sections)
        {
            var counts = await rows.GroupBy(r => r.Severity).Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Key, g => g.Count, ct);
            report.Append($"\n## {name} ({counts.Values.Sum()})");
            if (priorities)
                foreach (var severity in new[] { AuditSeverity.Critical, AuditSeverity.Warning, AuditSeverity.Info })
                    report.Append($" · {FindingClassification.Priority(AuditStatus.Failed, severity)} {counts.GetValueOrDefault(severity)}");
            report.Append("\n\n| Check | Category | Severity | Priority | Page | Site | Culture | Message |\n|---|---|---|---|---|---|---|---|\n");
            await foreach (var (r, scope) in Read(rows).WithCancellation(ct))
            {
                report.Append($"| {Cell(r.CheckId)} | {r.Category} | {r.Severity} | {FindingClassification.Priority(r.Status, r.Severity)} | {Cell(r.PageUrl)} | {scope?.SiteId} | {Cell(scope?.Culture)} | {Cell(Text(r, r.Message))} |\n");
                if (report.Length >= PartSize) await SendAsync(report, destination, ct);
            }
        }
        await SendAsync(report, destination, ct);
    }
}
