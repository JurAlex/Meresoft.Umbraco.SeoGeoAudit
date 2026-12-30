using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.Extensions.DependencyInjection;
using Meresoft.Umbraco.SeoGeoAudit.Security;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Models;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

using Umbraco.Extensions;

namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;

/// <summary>Backoffice endpoints for results.</summary>
[ApiController]
[Authorize(Policy = "BackOfficeAccess")]
[Route("umbraco/management/api/v1/seogeoaudit/runs/{runId:guid}/results")]
public sealed class ResultsController(AuditDbContext db) : ControllerBase
{
    [HttpGet("{resultId:guid}/score")]
    [Authorize(Policy = SeoGeoAuditPermissions.Read)]
    public async Task<IActionResult> PageScore(Guid runId, Guid resultId,
        [FromServices] IAuditCheckRegistry registry, CancellationToken ct)
    {
        if (!await db.VisibleRuns(User).AnyAsync(r => r.Id == runId, ct)) return NotFound();
        var target = await db.AuditRunCheckResults.AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == resultId && r.AuditRunId == runId, ct);
        if (target?.DocumentId == null) return NotFound();
        var query = db.AuditRunCheckResults.AsNoTracking().Where(r => r.AuditRunId == runId &&
            r.DocumentId == target.DocumentId && r.PageUrl == target.PageUrl);
        if (await db.Set<ResultScope>().FindAsync([resultId], ct) is { } scope)
            query = query.Where(r => db.Set<ResultScope>().Any(s => s.ResultId == r.Id &&
                s.SiteId == scope.SiteId && s.Culture == scope.Culture));
        var rows = await query.ToListAsync(ct);
        var version = (await RunMetrics.GetAsync(db, runId, ct))?.Version ?? 1;
        var scoring = new Engine.AuditScoring(registry, version);
        scoring.Add(rows);
        var score = scoring.Finish().Overall;
        if (version == 1) score = score with
            { HealthScore = Engine.AuditScoring.Percent(score.Passed, rows.Count), HasScore = rows.Count > 0 };
        return Ok(new { scoreVersion = version, score.HealthScore, score.HasScore, score.Coverage });
    }

    [HttpGet]
    [Authorize(Policy = SeoGeoAuditPermissions.Read)]
    public async Task<ActionResult<PageResponse<RunResultDto>>> Get(Guid runId, CancellationToken ct,
        AuditCategory? category = null, AuditStatus? status = null, AuditSeverity? severity = null, int page = 1, int pageSize = 50,
        [FromQuery] AuditCategory[]? categories = null, int? siteId = null, string? checkId = null,
        string? url = null, bool exactUrl = false, string? target = null, bool issues = false,
        string sort = "priority", bool descending = false, string? priority = null,
        string? documentType = null, int? templateId = null)
    {
        if (pageSize is < 1 or > 200 || page < 1 || page > int.MaxValue / pageSize)
            return BadRequest("Invalid pagination.");
        if (!await db.VisibleRuns(User).AnyAsync(r => r.Id == runId, ct)) return NotFound();

        var query = db.AuditRunCheckResults.AsNoTracking().Where(r => r.AuditRunId == runId);
        if (target is not (null or "Umbraco" or "Developer" or "Recommendation") || categories?.Any(c => !Enum.IsDefined(c)) == true)
            return BadRequest("Invalid result filter.");
        var scopes = db.Set<ResultScope>();
        if (siteId is int selected)
        {
            if (!User.HasSite(selected)) return Forbid();
            var roots = await SiteDiscovery.ReportIdsAsync(HttpContext.RequestServices, selected, ct);
            query = query.Where(r => scopes.Any(s => s.ResultId == r.Id && s.RunId == runId && roots.Contains(s.SiteId)));
        }
        if (categories is { Length: > 0 }) query = query.Where(r => categories.Contains(r.Category));
        if (issues) query = query.Where(r => r.Status == AuditStatus.Failed || r.Status == AuditStatus.Error);
        if (target == "Recommendation")
            query = query.Where(r => r.Status == AuditStatus.Failed && r.Severity == AuditSeverity.Recommendation);
        else if (target != null) query = query.Fixes(db, runId, target == "Umbraco", User.EditableDocuments());
        switch (Request.Query["missingGroup"].ToString())
        {
            case "page": query = query.Where(r => r.PageUrl == null); break;
            case "documentType": query = query.Where(r => !scopes.Any(s => s.ResultId == r.Id && s.DocumentType != null)); break;
            case "template": query = query.Where(r => !scopes.Any(s => s.ResultId == r.Id && s.TemplateId != null)); break;
            case "": break;
            default: return BadRequest("Invalid missing group.");
        }
        if (documentType != null)
            query = query.Where(r => scopes.Any(s => s.ResultId == r.Id && s.RunId == runId && s.DocumentType == documentType));
        if (templateId is int template)
        {
            // Zero selects pages without a template.
            int? stored = template == 0 ? null : template;
            query = query.Where(r => scopes.Any(s => s.ResultId == r.Id && s.RunId == runId && s.TemplateId == stored));
        }
        if (checkId != null) query = query.Where(r => r.CheckId == checkId);
        if (url != null) query = exactUrl ? query.Where(r => r.PageUrl == url)
            : query.Where(r => r.PageUrl != null && r.PageUrl.Contains(url));
        if (category.HasValue) query = query.Where(r => r.Category == category);
        if (status.HasValue) query = query.Where(r => r.Status == status);
        if (priority != null)
        {
            var level = Enum.GetValues<AuditSeverity>().Where(s => FindingClassification.Priority(AuditStatus.Failed, s) == priority).ToArray();
            if (level.Length == 0) return BadRequest("Invalid priority.");
            query = query.Where(r => r.Status == AuditStatus.Failed && level.Contains(r.Severity));
        }
        if (severity.HasValue) query = query.Where(r => r.Severity == severity);
        IOrderedQueryable<AuditRunCheckResult> Order<T>(System.Linq.Expressions.Expression<Func<AuditRunCheckResult, T>> key) =>
            descending ? query.OrderByDescending(key) : query.OrderBy(key);
        var ordered = sort switch
        {
            "priority" => query.OrderBy(r => r.Status != AuditStatus.Failed)
                .ThenBy(r => descending ? -(int)r.Severity : (int)r.Severity),
            "check" => Order(r => r.CheckId),
            "url" => Order(r => r.PageUrl),
            "duration" => Order(r => r.DurationMs),
            _ => null
        };
        if (ordered == null) return BadRequest("Invalid sort field.");
        int[]? counts = null;
        if (target != null)
        {
            var levels = await query.GroupBy(r => r.Severity).Select(g => new { Level = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Level, x => x.Count, ct);
            counts = [levels.GetValueOrDefault(AuditSeverity.Critical), levels.GetValueOrDefault(AuditSeverity.Warning),
                levels.GetValueOrDefault(AuditSeverity.Info), 0, levels.GetValueOrDefault(AuditSeverity.Recommendation)];
        }
        var total = counts?.Sum() ?? await query.CountAsync(ct);
        var rows = await ordered.ThenBy(r => r.CheckId).ThenBy(r => r.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var ids = rows.Select(r => r.Id).ToArray();
        var contexts = await db.Set<ResultScope>().AsNoTracking().Where(s => ids.Contains(s.ResultId))
            .ToDictionaryAsync(s => s.ResultId, ct);
        var keys = new Dictionary<int, (Guid Key, bool Varies)>();
        using var reference = HttpContext.RequestServices.GetRequiredService<global::Umbraco.Cms.Core.Web.IUmbracoContextFactory>().EnsureUmbracoContext();
        if (reference.UmbracoContext.Content is { } cache)
            foreach (var id in rows.Select(r => r.DocumentId).OfType<int>().Distinct())
                if (await cache.GetByIdAsync(id) is { } pageNode && User.CanAudit(pageNode)) keys[id] = (pageNode.Key, pageNode.ContentType.VariesByCulture());
        var settings = await HttpContext.RequestServices.GetRequiredService<IAuthorizationService>()
            .AuthorizeAsync(User, null, SeoGeoAuditPermissions.Settings);
        return new PageResponse<RunResultDto>(rows.Select(row =>
        {
            var context = contexts.GetValueOrDefault(row.Id);
            var canOpen = keys.TryGetValue(row.DocumentId ?? 0, out var key);
            return RunResultDto.From(row, canOpen && User.CanEdit(row.DocumentId!.Value) ? context?.EditorField : null, canOpen) with
            {
                CanIgnore = settings.Succeeded && context != null && User.HasSite(context.SiteId),
                DocumentType = context?.DocumentType,
                EditorVariant = canOpen ? key.Varies ? context?.Culture : "invariant" : null,
                DocumentKey = canOpen ? key.Key : null, SiteId = context?.SiteId, Culture = context?.Culture, Profile = context?.Profile,
                Scope = row.DocumentId != null ? "Page" : context == null ? "Installation" :
                    row.PageUrl?.Contains("#root-", StringComparison.Ordinal) == true ? "Site" : "Domain"
            };
        }).ToArray(), total, page, pageSize) { PriorityCounts = counts };
    }
}
