using Microsoft.AspNetCore.Http;
using Meresoft.Umbraco.SeoGeoAudit.Security;
using System.Buffers;
using System.Globalization;
using System.Runtime.CompilerServices;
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
    private readonly int[]? editable;

    /// <summary>Uses the requesting editor's document grants for backoffice exports.</summary>
    public ReportingService(IAuditRunRepository runs, AuditDbContext db, IHttpContextAccessor accessor)
        : this(runs, db) => editable = accessor.HttpContext?.User.EditableDocuments();

    private string? Field(AuditRunCheckResult result, ResultScope? scope) =>
        editable == null || editable.Contains(result.DocumentId ?? 0) ? scope?.EditorField : null;

    private const int PartSize = 32 * 1024;
    private const int BatchSize = 500;

    private sealed record Row(AuditRunCheckResult Result, ResultScope? Scope);
    private sealed record Group(AuditSeverity Severity, string CheckId, int Count);

    public async Task ExportAsync(Guid runId, ExportFormat format, Stream destination, CancellationToken ct)
    {
        var run = await runs.GetAsync(runId, ct) ?? throw new KeyNotFoundException($"Audit run {runId} not found.");
        var metrics = await RunMetrics.GetAsync(db, runId, ct);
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

    private static async Task<Group[]> GroupsAsync(IQueryable<AuditRunCheckResult> results, CancellationToken ct) =>
        [.. (await results.GroupBy(r => new { r.Severity, r.CheckId })
            .Select(g => new { g.Key.Severity, g.Key.CheckId, Count = g.Count() }).ToListAsync(ct))
            .Select(g => new Group(g.Severity, g.CheckId, g.Count))
            .OrderBy(g => g.Severity).ThenBy(g => g.CheckId, StringComparer.Ordinal)];

    // Batches follow the index on run, check and ID. No connection is held while a slow client receives them.
    private async IAsyncEnumerable<Row> Read(IQueryable<AuditRunCheckResult> results, Group[] groups,
        [EnumeratorCancellation] CancellationToken ct)
    {
        foreach (var check in groups)
        {
            var last = Guid.Empty;
            var read = 0;
            List<Row> batch;
            do
            {
                var after = last;
                batch = await (from result in results.Where(r => r.CheckId == check.CheckId && r.Severity == check.Severity &&
                                   r.Id.CompareTo(after) > 0).OrderBy(r => r.Id).Take(BatchSize)
                               join scope in db.Set<ResultScope>().AsNoTracking() on result.Id equals scope.ResultId into scopes
                               from scope in scopes.DefaultIfEmpty()
                               orderby result.Id
                               select new Row(result, scope)).ToListAsync(ct);
                foreach (var row in batch) yield return row;
                read += batch.Count;
                if (batch.Count > 0) last = batch[^1].Result.Id;
            } while (batch.Count == BatchSize);
            RequireAll(read, check.Count);
        }
    }

    private async IAsyncEnumerable<ResultScope> ReadScopes(Guid runId, [EnumeratorCancellation] CancellationToken ct)
    {
        var scopes = db.Set<ResultScope>().AsNoTracking().Where(s => s.RunId == runId);
        foreach (var site in await scopes.GroupBy(s => new { s.SiteId, s.Culture })
            .Select(g => new { g.Key.SiteId, g.Key.Culture, Count = g.Count() }).ToListAsync(ct))
        {
            var last = Guid.Empty;
            var read = 0;
            List<ResultScope> batch;
            do
            {
                var after = last;
                batch = await scopes.Where(s => s.SiteId == site.SiteId && s.Culture == site.Culture && s.ResultId.CompareTo(after) > 0)
                    .OrderBy(s => s.ResultId).Take(BatchSize).ToListAsync(ct);
                HashSet<Guid>? allowed = null;
                if (editable != null)
                {
                    var ids = batch.Where(x => x.EditorField != null).Select(x => x.ResultId).ToArray();
                    allowed = ids.Length == 0 ? [] : (await db.AuditRunCheckResults.AsNoTracking()
                        .Where(r => r.AuditRunId == runId && ids.Contains(r.Id) && r.DocumentId.HasValue && editable.Contains(r.DocumentId.Value))
                        .Select(r => r.Id).ToListAsync(ct)).ToHashSet();
                }
                foreach (var scope in batch)
                    yield return allowed == null || allowed.Contains(scope.ResultId) ? scope : scope with { EditorField = null };
                read += batch.Count;
                if (batch.Count > 0) last = batch[^1].ResultId;
            } while (batch.Count == BatchSize);
            RequireAll(read, site.Count);
        }
    }

    // Retention may delete the run between batches. A short report must not look complete.
    private static void RequireAll(int read, int expected)
    {
        if (read < expected) throw new InvalidOperationException("The audit run was deleted during the export.");
    }

    private IQueryable<AuditRunCheckResult> Results(Guid runId) =>
        db.AuditRunCheckResults.AsNoTracking().Where(r => r.AuditRunId == runId);

    // Text stored by retired checks may contain provider answers.
    private static string? Text(AuditRunCheckResult row, string? value) => CheckScopes.Retired(row.CheckId) ? null : value;

    private static string? Join(Violations.List? violations, string separator) => violations == null ? null
        : string.Join(separator, violations.Items.Select(v => v.Note == null ? v.Target : $"{v.Target} ({v.Note})"));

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

        var results = Results(run.Id);
        json.WriteStartObject();
        json.WritePropertyName("run");
        JsonSerializer.Serialize(json, run);
        json.WriteStartArray("results");
        await foreach (var (r, scope) in Read(results, await GroupsAsync(results, ct), ct))
        {
            JsonSerializer.Serialize(json, new
            {
                r.Id, r.AuditRunId, r.CheckId, r.Category, r.Severity, r.Status, OriginalStatus = r.Status == AuditStatus.Ignored ? AuditStatus.Failed : r.Status, Message = Text(r, r.Message), r.PageUrl, r.DocumentId,
                DetailsJson = Text(r, r.DetailsJson), r.DurationMs, priority = FindingClassification.Priority(r.Status, r.Severity),
                resolutionTarget = FindingClassification.Target(r, Field(r, scope))
            });
            await SendPartAsync(PartSize);
        }
        json.WriteEndArray();
        json.WriteStartObject("contexts");
        await foreach (var scope in ReadScopes(run.Id, ct))
        {
            json.WritePropertyName(scope.ResultId.ToString());
            JsonSerializer.Serialize(json, scope);
            await SendPartAsync(PartSize);
        }
        json.WriteEndObject();
        json.WriteString("configurationNote", AuditConfiguration.ExportNote(metrics));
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
        if (metrics != null) csv.Append(",ScoreVersion,HealthScore,HasScore,Coverage,Skipped,Errors,SEO,GEO,CategoryScore,GeoRecommendations");
        csv.Append(",ConfigurationFingerprint,ConfigurationNote,Profile");
        if (metrics != null) csv.Append(",ScoreLimits");
        csv.Append(",ViolationCount,Violations\r\n");
        var results = Results(run.Id);
        await foreach (var (r, scope) in Read(results, await GroupsAsync(results, ct), ct))
        {
            csv.AppendJoin(',', Cell(r.CheckId), r.Category, r.Severity, r.Status,
                Cell(Text(r, r.Message)), Cell(r.PageUrl), r.DocumentId, r.DurationMs, scope?.SiteId, Cell(scope?.Culture),
                FindingClassification.Priority(r.Status, r.Severity), FindingClassification.Target(r, Field(r, scope)));
            if (metrics != null)
                csv.AppendJoin(',', "", metrics.Version, Value(metrics.Overall), metrics.Overall.HasScore,
                    metrics.Overall.Coverage.ToString(CultureInfo.InvariantCulture),
                    metrics.Overall.Skipped, metrics.Overall.Errors, Value(metrics.Seo), Value(metrics.Geo),
                    Value(metrics.Categories[r.Category.ToString()]), metrics.GeoRecommendations);
            csv.Append(',').Append(Cell(metrics?.ConfigurationFingerprint)).Append(',').Append(Cell(AuditConfiguration.ExportNote(metrics)));
            csv.Append(',').Append(Cell(scope?.Profile));
            if (metrics != null) csv.Append(',').AppendJoin(';', metrics.Blockers.Select(b => b.Possible ? $"{b.SiteId}:Possible:{b.Reason}:{b.EvidenceGap}" : $"{b.SiteId}:{b.Reason}"));
            var violations = Violations.Read(Text(r, r.DetailsJson));
            csv.Append(',').Append(violations?.Total).Append(',').Append(Cell(Join(violations, " | "))).Append("\r\n");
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
        report.AppendLine(AuditConfiguration.ExportNote(metrics));
        if (AuditConfiguration.Known(metrics)) report.AppendLine($"Configuration: {metrics!.ConfigurationFingerprint}");
        if (metrics != null)
        {
            static string Value(Score? score) => score is { HasScore: true } ? $"{score.HealthScore}%" : "No data";
            var score = metrics.Overall;
            report.AppendLine($"Coverage {score.Coverage}% · Skipped {score.Skipped} · Errors {score.Errors}");
            report.AppendLine("GEO Readiness does not measure visibility in generative models.");
            if (metrics.GeoRecommendations is int count) report.AppendLine($"Experimental GEO recommendations: {count}");
            foreach (var blocker in metrics.Blockers)
                report.AppendLine(blocker.Possible
                    ? $"> Site {blocker.SiteId}: Possible blocker: {blocker.Text}. {blocker.EvidenceGap}."
                    : $"> Site {blocker.SiteId}: {blocker.Text}. " + (metrics.Capped
                    ? $"The score is limited to {blocker.Cap}%." : $"The score of this site is limited to {blocker.Cap}%."));
            if (metrics.Blockers.Count > 0) report.AppendLine();
            report.AppendLine($"SEO {Value(metrics.Seo)} · GEO Readiness {Value(metrics.Geo)}");
            foreach (var category in metrics.Categories)
                report.AppendLine($"- {category.Key} {Value(category.Value)}");
        }

        var results = Results(run.Id);
        var failed = results.Where(r => r.Status == AuditStatus.Failed);
        var recommended = failed.Where(r => r.Severity == AuditSeverity.Recommendation);
        (string Name, bool Priorities, IQueryable<AuditRunCheckResult> Rows)[] sections =
        [
            ("Fix in Umbraco", true, failed.Fixes(db, run.Id, inUmbraco: true, editable)),
            ("Developer", true, failed.Fixes(db, run.Id, inUmbraco: false, editable)),
            ("Recommendations", false, recommended.Where(r => r.CheckId != CheckScopes.DiagnosticId)),
            ("CMS diagnostics", false, recommended.Where(r => r.CheckId == CheckScopes.DiagnosticId)),
            ("Ignored failures", false, results.Where(r => r.Status == AuditStatus.Ignored)),
            ("Check errors", false, results.Where(r => r.Status == AuditStatus.Error))
        ];
        foreach (var (name, priorities, rows) in sections)
        {
            var groups = await GroupsAsync(rows, ct);
            report.Append($"\n## {name} ({groups.Sum(g => g.Count)})");
            if (priorities)
                foreach (var severity in new[] { AuditSeverity.Critical, AuditSeverity.Warning, AuditSeverity.Info })
                    report.Append($" · {FindingClassification.Priority(AuditStatus.Failed, severity)} {groups.Where(g => g.Severity == severity).Sum(g => g.Count)}");
            report.Append("\n\n| Check | Category | Severity | Priority | Page | Site | Culture | Message | Violations |\n|---|---|---|---|---|---|---|---|---|\n");
            await foreach (var (r, scope) in Read(rows, groups, ct))
            {
                var violations = Violations.Read(Text(r, r.DetailsJson));
                var list = violations == null ? "" : $"{violations.Total}{(violations.Complete ? "" : "+")}: {Join(violations, "; ")}";
                report.Append($"| {Cell(r.CheckId)} | {r.Category} | {r.Severity} | {FindingClassification.Priority(r.Status, r.Severity)} | {Cell(r.PageUrl)} | {scope?.SiteId} | {Cell(scope?.Culture)} | {Cell(Text(r, r.Message))} | {Cell(list)} |\n");
                if (report.Length >= PartSize) await SendAsync(report, destination, ct);
            }
        }
        await SendAsync(report, destination, ct);
    }
}
