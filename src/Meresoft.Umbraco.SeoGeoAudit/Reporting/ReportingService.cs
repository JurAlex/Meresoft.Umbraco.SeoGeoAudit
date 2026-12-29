using Meresoft.Umbraco.SeoGeoAudit.Engine;
using System.Text;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;

namespace Meresoft.Umbraco.SeoGeoAudit.Reporting;

/// <summary>Formats audit data as UTF-8 CSV, JSON or Markdown.</summary>
public sealed class ReportingService(IAuditRunRepository runs, ICheckResultRepository checks, AuditDbContext? db = null) : IReportingService
{
    public async Task<Stream> ExportAsync(Guid runId, ExportFormat format, CancellationToken ct)
    {
        var (run, results) = await LoadAsync(runId, ct);
        var contexts = await ResultScope.LoadAsync(db, runId, ct);
        var metrics = await RunMetrics.GetAsync(db, runId, ct);
        var scoreVersion = metrics?.Version ?? 1;
        var text = format switch
        {
            ExportFormat.Csv => Csv(results, contexts, metrics, ct),
            ExportFormat.Json => JsonSerializer.Serialize(new { run, results = results.Select(r => new
            {
                r.Id, r.AuditRunId, r.CheckId, r.Category, r.Severity, r.Status, r.Message, r.PageUrl, r.DocumentId,
                r.DetailsJson, r.DurationMs, priority = FindingClassification.Priority(r.Status, r.Severity),
                resolutionTarget = FindingClassification.Target(r, contexts.GetValueOrDefault(r.Id)?.EditorField)
            }), contexts, scoreVersion, metrics }),
            ExportFormat.Markdown => Markdown(run, results, contexts, metrics, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };
        return new MemoryStream(Encoding.UTF8.GetBytes(text), writable: false);
    }

    public async Task<string> BuildMarkdownAsync(Guid runId, CancellationToken ct)
    {
        var (run, results) = await LoadAsync(runId, ct);
        return Markdown(run, results, await ResultScope.LoadAsync(db, runId, ct), await RunMetrics.GetAsync(db, runId, ct), ct);
    }

    private async Task<(AuditRun, IReadOnlyList<AuditRunCheckResult>)> LoadAsync(Guid id, CancellationToken ct)
    {
        var run = await runs.GetAsync(id, ct) ?? throw new KeyNotFoundException($"Audit run {id} not found.");
        return (run, await checks.GetByRunAsync(id, ct));
    }

    private static string Csv(IEnumerable<AuditRunCheckResult> results, Dictionary<Guid, ResultScope> contexts, AuditMetrics? metrics, CancellationToken ct)
    {
        static string Cell(string? value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (value[0] is '\t' or '\r' or '\n' || value.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@')
                value = "'" + value;
            return value.IndexOfAny([',', '"', '\r', '\n']) < 0 ? value : "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        var csv = new StringBuilder("CheckId,Category,Severity,Status,Message,PageUrl,DocumentId,DurationMs,SiteId,Culture,priority,resolutionTarget");
        if (metrics != null) csv.Append(",ScoreVersion,HealthScore,HasScore,Coverage,Skipped,Errors,SEO,GEO,CategoryScore");
        csv.Append(",Profile");
        if (metrics != null) csv.Append(",ScoreLimits");
        csv.Append("\r\n");
        static string Value(Score? score) => score is { HasScore: true }
            ? score.HealthScore.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
        foreach (var r in results)
        {
            ct.ThrowIfCancellationRequested();
            csv.AppendJoin(',', Cell(r.CheckId), r.Category, r.Severity, r.Status,
                Cell(r.Message), Cell(r.PageUrl), r.DocumentId, r.DurationMs, contexts.GetValueOrDefault(r.Id)?.SiteId, Cell(contexts.GetValueOrDefault(r.Id)?.Culture), FindingClassification.Priority(r.Status, r.Severity),
                FindingClassification.Target(r, contexts.GetValueOrDefault(r.Id)?.EditorField));
            if (metrics != null)
                csv.AppendJoin(',', "", metrics.Version, Value(metrics.Overall), metrics.Overall.HasScore,
                    metrics.Overall.Coverage.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    metrics.Overall.Skipped, metrics.Overall.Errors, Value(metrics.Seo), Value(metrics.Geo),
                    Value(metrics.Categories[r.Category.ToString()]));
            csv.Append(',').Append(Cell(contexts.GetValueOrDefault(r.Id)?.Profile));
            if (metrics != null) csv.Append(',').AppendJoin(';', metrics.Blockers.Select(b => $"{b.SiteId}:{b.Reason}"));
            csv.Append("\r\n");
        }
        return csv.ToString();
    }

    private static string Markdown(AuditRun run, IEnumerable<AuditRunCheckResult> results, Dictionary<Guid, ResultScope> contexts, AuditMetrics? metrics, CancellationToken ct)
    {
        static string Cell(string? value) => (value ?? "").Replace("\\", "\\\\").Replace("|", "\\|")
            .ReplaceLineEndings(" ").Replace("<", "&lt;").Replace(">", "&gt;");

        var report = new StringBuilder("# Audit report\n\n**Health score:** ")
            .Append(metrics?.Overall.HasScore == false || run.TotalChecks == 0 ? "No data" :
                run.HealthScore.ToString(System.Globalization.CultureInfo.InvariantCulture))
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
        var groups = results.Where(r => r.Status is AuditStatus.Failed or AuditStatus.Error)
            .ToLookup(r => r.Status == AuditStatus.Failed && CheckScopes.Diagnostic(r.CheckId) && r.Severity == AuditSeverity.Recommendation ? "Diagnostic"
                : r.Status == AuditStatus.Failed && r.Severity == AuditSeverity.Recommendation ? "Recommendation"
                : FindingClassification.Target(r, contexts.GetValueOrDefault(r.Id)?.EditorField) ?? "Error");
        foreach (var target in new[] { "Umbraco", "Developer", "Recommendation", "Diagnostic", "Error" })
        {
            var group = groups[target].OrderBy(r => r.Severity).ThenBy(r => r.CheckId).ThenBy(r => r.Id).ToArray();
            var name = target switch { "Umbraco" => "Fix in Umbraco", "Error" => "Check errors",
                "Recommendation" => "Recommendations", "Diagnostic" => "CMS diagnostics", _ => "Developer" };
            report.Append($"\n## {name} ({group.Length})");
            if (target is "Umbraco" or "Developer")
                foreach (var severity in new[] { AuditSeverity.Critical, AuditSeverity.Warning, AuditSeverity.Info })
                    report.Append($" · {FindingClassification.Priority(AuditStatus.Failed, severity)} {group.Count(r => r.Severity == severity)}");
            report.Append("\n\n| Check | Category | Severity | Priority | Page | Site | Culture | Message |\n|---|---|---|---|---|---|---|---|\n");
            foreach (var r in group)
            {
                ct.ThrowIfCancellationRequested();
                report.Append($"| {Cell(r.CheckId)} | {r.Category} | {r.Severity} | {FindingClassification.Priority(r.Status, r.Severity)} | {Cell(r.PageUrl)} | {contexts.GetValueOrDefault(r.Id)?.SiteId} | {Cell(contexts.GetValueOrDefault(r.Id)?.Culture)} | {Cell(r.Message)} |\n");
            }
        }
        return report.ToString();
    }
}
