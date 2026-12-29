using Meresoft.Umbraco.SeoGeoAudit.Abstractions;

namespace Meresoft.Umbraco.SeoGeoAudit.Reporting;

/// <summary>Exports stored audit runs and builds Markdown failure summaries.</summary>
public interface IReportingService
{
    /// <summary>Writes the report as it is read. An unknown run throws before anything is written.</summary>
    Task ExportAsync(Guid runId, ExportFormat format, Stream destination, CancellationToken ct);
    Task<string> BuildMarkdownAsync(Guid runId, CancellationToken ct);
}
