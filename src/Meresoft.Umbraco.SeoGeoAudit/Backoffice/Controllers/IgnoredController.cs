using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Meresoft.Umbraco.SeoGeoAudit.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Web;

namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;

/// <summary>Accepted findings. They apply from the next audit and never change a stored report.</summary>
[Route("umbraco/management/api/v1/seogeoaudit/ignored")]
public sealed class IgnoredController(AuditDbContext db, IUmbracoContextFactory contexts,
    IBackOfficeSecurityAccessor security) : AuditControllerBase
{
    /// <summary>The finding to accept and how far the decision reaches.</summary>
    public sealed record Finding(Guid RunId, Guid ResultId, string Scope, string Reason, DateOnly? Until);

    [HttpGet]
    [Authorize(Policy = SeoGeoAuditPermissions.Read)]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        using var reference = contexts.EnsureUmbracoContext();
        var sites = await SiteDiscovery.ReadAsync(HttpContext.RequestServices, ct);
        var visible = new List<object>();
        foreach (var rule in await db.Set<IgnoreRule>().AsNoTracking().OrderByDescending(r => r.CreatedAtUtc).ThenBy(r => r.Id).ToListAsync(ct))
        {
            var page = rule.DocumentId is { } id ? await PageAsync(reference, id) : null;
            var canRemove = rule.RestoredAtUtc == null && CanManage(rule, page, sites);
            // Everyone whose report the rule changes can see it.
            if (!canRemove && !Affected(rule, sites).Any(root => User.HasSite(root))) continue;
            visible.Add(new
            {
                rule.Id, siteId = rule.RootId, rule.CheckId, rule.DocumentType, rule.DocumentId, documentKey = page?.Key, documentName = page?.Name,
                rule.RestoredAtUtc, rule.RestoredByUserId, rule.Reason, rule.ExpiresAtUtc, rule.CreatedAtUtc, rule.CreatedBy, expired = rule.ExpiresAtUtc <= DateTime.UtcNow, canRemove
            });
        }
        return Ok(visible);
    }

    [HttpPost]
    [Authorize(Policy = SeoGeoAuditPermissions.Run)]
    [Authorize(Policy = SeoGeoAuditPermissions.Read)]
    public async Task<IActionResult> Create(Finding request, CancellationToken ct)
    {
        if (security.BackOfficeSecurity?.CurrentUser is not { } user) return Forbid();
        var reason = request.Reason.Trim();
        if (reason.Length is 0 or > IgnoreRule.MaxReason) return BadRequest($"Enter a reason of up to {IgnoreRule.MaxReason} characters.");
        // The rule stays in force through the chosen day.
        var expires = request.Until?.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        if (expires <= DateTime.UtcNow) return BadRequest("The end date must not be in the past.");

        // Everything that decides the reach comes from the stored finding, not from the caller.
        var found = await (from row in db.AuditRunCheckResults.AsNoTracking()
                           join scope in db.Set<ResultScope>() on row.Id equals scope.ResultId
                           where row.Id == request.ResultId && row.AuditRunId == request.RunId
                           select new { row, scope }).SingleOrDefaultAsync(ct);
        if (found == null) return NotFound();
        using var reference = contexts.EnsureUmbracoContext();
        var page = found.row.DocumentId is { } documentId ? await PageAsync(reference, documentId) : null;
        if (!await db.VisibleRuns(User).AnyAsync(r => r.Id == request.RunId, ct) && (page == null || !User.CanAudit(page))) return NotFound();
        if (found.row.Status != AuditStatus.Failed) return BadRequest("Only failed checks can be ignored.");
        if (!IgnoreRule.Scopes(found.row.CheckId, found.row.DocumentId).Contains(request.Scope))
            return BadRequest("The finding cannot be ignored for this scope.");

        var rule = new IgnoreRule
        {
            Id = Guid.NewGuid(), RootId = found.scope.SourceRootId ?? found.scope.SiteId, CheckId = found.row.CheckId,
            DocumentType = request.Scope == "DocumentType" ? found.scope.DocumentType : null,
            DocumentId = request.Scope == "Page" ? found.row.DocumentId : null, Reason = reason, CreatedBy = ""
        };
        if (request.Scope == "DocumentType" && rule.DocumentType == null) return BadRequest("The document type was not recorded.");
        if (!CanManage(rule, page, await SiteDiscovery.ReadAsync(HttpContext.RequestServices, ct))) return Forbid();

        var existing = await db.Set<IgnoreRule>().FirstOrDefaultAsync(r => r.RestoredAtUtc == null && r.RootId == rule.RootId && r.CheckId == rule.CheckId &&
            r.DocumentType == rule.DocumentType && r.DocumentId == rule.DocumentId, ct);
        if (existing != null)
        {
            existing.RestoredAtUtc = DateTime.UtcNow;
            existing.RestoredByUserId = user.Id;
        }
        db.Add(existing = rule);
        existing.Reason = reason;
        existing.ExpiresAtUtc = expires;
        existing.CreatedAtUtc = DateTime.UtcNow;
        existing.CreatedByUserId = user.Id;
        existing.CreatedBy = string.IsNullOrEmpty(user.Name) ? $"user {user.Id}" : user.Name;
        await db.SaveChangesAsync(ct);
        return StatusCode(StatusCodes.Status201Created, new { existing.Id });
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = SeoGeoAuditPermissions.Run)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        if (await db.Set<IgnoreRule>().SingleOrDefaultAsync(r => r.Id == id, ct) is not { } rule) return NotFound();
        using var reference = contexts.EnsureUmbracoContext();
        if (!CanManage(rule, rule.DocumentId is { } page ? await PageAsync(reference, page) : null,
                await SiteDiscovery.ReadAsync(HttpContext.RequestServices, ct))) return NotFound();
        if (rule.RestoredAtUtc != null) return NotFound();
        if (security.BackOfficeSecurity?.CurrentUser is not { } user) return Forbid();
        rule.RestoredAtUtc = DateTime.UtcNow;
        rule.RestoredByUserId = user.Id;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private static async Task<IPublishedContent?> PageAsync(UmbracoContextReference reference, int id) =>
        reference.UmbracoContext.Content is { } cache ? await cache.GetByIdAsync(id) : null;

    /// <summary>
    /// A site check describes every root that shares the site. A page check stays within the root of the page.
    /// The result is empty when the site is not published now, because its other roots are then unknown.
    /// </summary>
    private static int[] Affected(IgnoreRule rule, AuditSite[] sites) =>
        CheckScopes.IsPage(rule.CheckId) ? [rule.RootId] : sites.FirstOrDefault(site => site.Contains(rule.RootId))?.Ids ?? [];

    private bool CanManage(IgnoreRule rule, IPublishedContent? page, AuditSite[] sites) =>
        (Affected(rule, sites) is { Length: > 0 } roots ? roots.All(root => User.HasSite(root)) : User.HasAllSites()) || rule.DocumentId != null && page != null && User.CanAudit(page);
}
