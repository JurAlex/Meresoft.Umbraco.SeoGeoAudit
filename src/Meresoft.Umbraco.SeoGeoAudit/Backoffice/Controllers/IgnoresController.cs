using System.Text.Json;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Meresoft.Umbraco.SeoGeoAudit.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Umbraco.Cms.Core.Security;

namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;

/// <summary>A decision about future failures of the check identified by a stored result.</summary>
public sealed record IgnoreRequest(Guid ResultId, string Scope, string Reason, DateTimeOffset? UntilUtc);

/// <summary>Site-scoped decisions, including expired and restored exceptions.</summary>
[ApiController, Authorize(Policy = "BackOfficeAccess"), Authorize(Policy = SeoGeoAuditPermissions.Read)]
[Authorize(Policy = SeoGeoAuditPermissions.Settings)]
[Route("umbraco/management/api/v1/seogeoaudit/ignores")]
[ResponseCache(NoStore = true)]
public sealed class IgnoresController(AuditDbContext db, IBackOfficeSecurityAccessor security, TimeProvider clock) : ControllerBase
{
    private static readonly SemaphoreSlim Writer = new(1, 1);

    private IQueryable<AuditSetting> Rules(int siteId) => db.AuditSettings
        .Where(r => r.SiteId == siteId && r.Key.StartsWith(IgnoreRule.Prefix));

    [HttpGet]
    public async Task<IActionResult> List(int siteId, CancellationToken ct)
    {
        if (!User.HasSite(siteId)) return Forbid();
        var rows = await Rules(siteId).AsNoTracking().OrderByDescending(r => r.UpdatedAtUtc).ToListAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        return Ok(rows.Select(IgnoreRule.Read).OfType<IgnoreRule>().Select(rule => new { rule, active = rule.Active(now) }));
    }

    [HttpPost]
    [RequestSizeLimit(8192)]
    public async Task<IActionResult> Ignore(IgnoreRequest input, CancellationToken ct)
    {
        if (security.BackOfficeSecurity?.CurrentUser is not { } user) return Forbid();
        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 500 ||
            input.Scope is not ("page" or "documentType" or "site")) return BadRequest();
        var source = await (from row in db.AuditRunCheckResults
                            join scope in db.Set<ResultScope>() on row.Id equals scope.ResultId
                            join run in db.VisibleRuns(User) on row.AuditRunId equals run.Id
                            where row.Id == input.ResultId && row.Status == AuditStatus.Failed &&
                                run.Status == AuditRunStatus.Completed && scope.RunId == run.Id
                            select new { row.CheckId, row.DocumentId, scope.SiteId, scope.DocumentType }).SingleOrDefaultAsync(ct);
        if (source == null) return NotFound();
        if (!User.HasSite(source.SiteId)) return Forbid();
        if ((input.Scope == "page" && source.DocumentId == null) ||
            (input.Scope == "documentType" && source.DocumentType == null)) return BadRequest();
        await Writer.WaitAsync(ct);
        try
        {
            var now = clock.GetUtcNow().UtcDateTime;
            if (input.UntilUtc?.UtcDateTime <= now) return BadRequest("Expiry must be in the future.");
            var rule = new IgnoreRule(Guid.NewGuid(), source.SiteId, source.CheckId, input.Scope,
                input.Scope == "page" ? source.DocumentId : null, input.Scope == "documentType" ? source.DocumentType : null,
                input.Reason.Trim(), user.Id, now, input.UntilUtc?.UtcDateTime);
            var prior = await Rules(source.SiteId).AsNoTracking().ToListAsync(ct);
            if (prior.Select(IgnoreRule.Read).OfType<IgnoreRule>().Any(r => r.Active(now) && r.CheckId == rule.CheckId &&
                r.Scope == rule.Scope && r.DocumentId == rule.DocumentId && r.DocumentType == rule.DocumentType))
                return Conflict("Already ignored.");
            db.Add(new AuditSetting { Id = rule.Id, Key = IgnoreRule.Prefix + rule.Id, SiteId = rule.SiteId,
                UpdatedAtUtc = now, UpdatedByUserId = user.Id, ValueJson = JsonSerializer.Serialize(rule) });
            await db.SaveChangesAsync(ct);
            return Ok(rule);
        }
        finally { Writer.Release(); }
    }

    [HttpPost("{id:guid}/restore")]
    public async Task<IActionResult> Restore(Guid id, int siteId, CancellationToken ct)
    {
        if (!User.HasSite(siteId) || security.BackOfficeSecurity?.CurrentUser is not { } user) return Forbid();
        await Writer.WaitAsync(ct);
        try
        {
            var row = await Rules(siteId).SingleOrDefaultAsync(r => r.Id == id, ct);
            if (row == null || IgnoreRule.Read(row) is not { } rule) return NotFound();
            var now = clock.GetUtcNow().UtcDateTime;
            if (!rule.Active(now)) return Conflict();
            row.UpdatedAtUtc = now;
            row.UpdatedByUserId = user.Id;
            row.ValueJson = JsonSerializer.Serialize(rule with { RestoredUtc = now, RestoredBy = user.Id });
            await db.SaveChangesAsync(ct);
            return Ok(new { id });
        }
        finally { Writer.Release(); }
    }
}
