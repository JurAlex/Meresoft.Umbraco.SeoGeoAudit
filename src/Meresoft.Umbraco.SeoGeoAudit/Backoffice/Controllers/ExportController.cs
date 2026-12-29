using Microsoft.EntityFrameworkCore;
using Meresoft.Umbraco.SeoGeoAudit.Security;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Reporting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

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
            Response.ContentType = mime + "; charset=utf-8";
            var disposition = new ContentDispositionHeaderValue("attachment");
            disposition.SetHttpFileName($"audit-{runId}.{extension}");
            Response.Headers.ContentDisposition = disposition.ToString();
            // A failure after the first part aborts the connection, so the browser reports a broken download.
            await reports.ExportAsync(runId, type, Response.Body, ct);
            return new EmptyResult();
        }
        catch (KeyNotFoundException) when (!Response.HasStarted)
        {
            Response.Clear();
            return NotFound();
        }
    }
}
