using Meresoft.Umbraco.SeoGeoAudit.Abstractions;

namespace Meresoft.Umbraco.SeoGeoAudit.Reporting;

/// <summary>Exports stored audit runs and builds Markdown failure summaries.</summary>
public interface IReportingService
{
    Task<Stream> ExportAsync(Guid runId, ExportFormat format, CancellationToken ct);
    Task<string> BuildMarkdownAsync(Guid runId, CancellationToken ct);
}
