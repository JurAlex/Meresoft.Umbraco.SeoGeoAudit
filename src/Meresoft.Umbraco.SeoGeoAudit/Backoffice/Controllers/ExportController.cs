using Microsoft.EntityFrameworkCore;
using Meresoft.Umbraco.SeoGeoAudit.Security;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Reporting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;

/// <summary>Backoffice endpoints for export.</summary>
[ApiController]
[Authorize(Policy = "BackOfficeAccess")]
[Route("umbraco/management/api/v1/seogeoaudit/runs/{runId:guid}/export")]
public sealed class ExportController(IReportingService reports, Data.AuditDbContext db) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = SeoGeoAuditPermissions.Export)]
    public async Task<IActionResult> Get(Guid runId, CancellationToken ct, string format = "csv")
    {
        if (!await db.VisibleRuns(User).AnyAsync(r => r.Id == runId, ct)) return NotFound();
        var extension = format.ToLowerInvariant();
        if (extension is not ("csv" or "json" or "md")) return BadRequest("Expected csv, json or md.");
        var (type, mime) = extension switch
        {
            "csv" => (ExportFormat.Csv, "text/csv"),
            "json" => (ExportFormat.Json, "application/json"),
            _ => (ExportFormat.Markdown, "text/markdown")
        };
        try
        {
            var stream = await reports.ExportAsync(runId, type, ct);
            return File(stream, mime + "; charset=utf-8", $"audit-{runId}.{extension}");
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }
}
