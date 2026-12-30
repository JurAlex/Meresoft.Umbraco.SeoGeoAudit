using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Umbraco.Cms.Core.Security;
using Meresoft.Umbraco.SeoGeoAudit.Security;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Models;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Umbraco.Cms.Core.Web;

using Umbraco.Extensions;

namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;

/// <summary>Backoffice endpoints for runs.</summary>
[Route("umbraco/management/api/v1/seogeoaudit/runs")]
public sealed class RunsController(AuditDbContext db, ISeoGeoAuditService service,
    IServiceScopeFactory scopes, IHostApplicationLifetime lifetime, ILogger<RunsController> logger) : AuditControllerBase
{
    [HttpGet]
    [Authorize(Policy = SeoGeoAuditPermissions.Read)]
    public async Task<ActionResult<PageResponse<RunDetailDto>>> List(CancellationToken ct,
        int? siteId = null, AuditRunStatus? status = null, DateTime? from = null, DateTime? to = null,
        int page = 1, int pageSize = 20, bool siteAuditsOnly = false)
    {
        if (pageSize is < 1 or > 200 || page < 1 || page > int.MaxValue / pageSize)
            return BadRequest("Invalid pagination.");
        var query = db.VisibleRuns(User);
        if (siteAuditsOnly) query = query.SiteAudits();
        if (siteId is int selected)
        {
            var ids = await SiteDiscovery.ReportIdsAsync(HttpContext.RequestServices, selected, ct);
            query = query.Where(r => r.SiteId.HasValue && ids.Contains(r.SiteId.Value) ||
                db.Set<ResultScope>().Any(s => s.RunId == r.Id && ids.Contains(s.SiteId)));
        }
        if (status.HasValue) query = query.Where(r => r.Status == status);
        if (from.HasValue) query = query.Where(r => r.StartedAtUtc >= from);
        if (to.HasValue) query = query.Where(r => r.StartedAtUtc <= to);
        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(r => r.StartedAtUtc).ThenBy(r => r.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var metrics = await RunMetrics.LoadAsync(db, rows.Select(r => r.Id).ToArray(), ct);
        return new PageResponse<RunDetailDto>(rows.Select(r => RunDetailDto.From(r, metrics.GetValueOrDefault(r.Id))).ToArray(), total, page, pageSize);
    }

    [HttpGet("scope")]
    [Authorize(Policy = SeoGeoAuditPermissions.Read)]
    public async Task<IActionResult> Scope([FromServices] IAuditCheckRegistry registry, CancellationToken ct)
    {
        var groups = await SiteDiscovery.ReadAsync(HttpContext.RequestServices, ct);
        var sites = groups.Where(site => site.Roots.All(root => User.HasSite(root.Id)))
            .Select(site => new { site.Id, site.Name, rootIds = site.Ids,
                cultures = site.Roots.SelectMany(root => root.Cultures.Keys).Where(c => !string.IsNullOrEmpty(c)).Distinct(StringComparer.OrdinalIgnoreCase) });
        return Ok(new { sites, all = User.HasAllSites(), categories = registry.GetAll()
            .GroupBy(c => c.Category.ToString()).ToDictionary(g => g.Key, g => g.Select(c => c.Id).ToArray()) });
    }

    [HttpGet("{id:guid}/progress")]
    [Authorize(Policy = SeoGeoAuditPermissions.Run)]
    public Task<IActionResult> Progress(Guid id, CancellationToken ct) => ControlAsync(id, false, ct);

    [HttpPost("{id:guid}/cancel")]
    [Authorize(Policy = SeoGeoAuditPermissions.Run)]
    public Task<IActionResult> Cancel(Guid id, CancellationToken ct) => ControlAsync(id, true, ct);

    private async Task<IActionResult> ControlAsync(Guid id, bool cancel, CancellationToken ct)
    {
        var sp = HttpContext.RequestServices;
        if (sp.GetRequiredService<IBackOfficeSecurityAccessor>().BackOfficeSecurity?.CurrentUser is not { } user) return Forbid();
        // A page audit can be started without access to the reports of its site.
        var record = await db.AuditRuns.AsNoTracking()
            .Where(r => r.Id == id && EF.Property<int?>(r, "OwnerUserId") == user.Id)
            .Where(r => EF.Property<bool?>(r, "IsSiteAudit") == false || db.VisibleRuns(User).Any(v => v.Id == r.Id))
            .Select(r => new { r.Status, planned = EF.Property<int?>(r, "PlannedPages"),
                processed = EF.Property<int?>(r, "ProcessedPages") }).SingleOrDefaultAsync(ct);
        if (record == null) return NotFound();
        sp.GetRequiredService<ActiveAudits>().TryGetValue(id, out var active);
        if (cancel)
        {
            if (active == null || record.Status != AuditRunStatus.Running) return Conflict();
            try { await active.Stop.CancelAsync(); }
            catch (ObjectDisposedException) { return Conflict(); }
        }
        return Ok(new { status = record.Status.ToString(), planned = active?.Planned ?? record.planned,
            processed = active?.Processed ?? record.processed, canCancel = active != null && !active.Stop.IsCancellationRequested });
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = SeoGeoAuditPermissions.Read)]
    public async Task<ActionResult<RunDetailDto>> Get(Guid id, CancellationToken ct)
    {
        if (await db.VisibleRuns(User).SingleOrDefaultAsync(r => r.Id == id, ct) is not { } run) return NotFound();
        var dto = RunDetailDto.From(run, await RunMetrics.GetAsync(db, id, ct));
        if (dto.PriorityCounts != null) return dto;
        var counts = await db.AuditRunCheckResults.Where(r => r.AuditRunId == id &&
            (r.Status == AuditStatus.Error || r.Status == AuditStatus.Failed))
            .GroupBy(r => r.Status == AuditStatus.Error ? 3 : r.Severity == AuditSeverity.Recommendation ? 4 : (int)r.Severity)
            .Select(g => new { Index = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Index, x => x.Count, ct);
        return dto with { PriorityCounts = Enumerable.Range(0, 5).Select(i => counts.GetValueOrDefault(i)).ToArray() };
    }

    [HttpGet("{id:guid}/diff/{fromRunId:guid}")]
    [Authorize(Policy = SeoGeoAuditPermissions.Read)]
    public async Task<ActionResult<AuditDiffDto>> Diff(Guid id, Guid fromRunId, CancellationToken ct, int page = 1, int pageSize = 200)
    {
        if (pageSize is < 1 or > 200 || page < 1 || page > int.MaxValue / pageSize)
            return BadRequest("Invalid pagination.");
        if (!await db.VisibleRuns(User).AnyAsync(r => r.Id == id, ct) || !await db.VisibleRuns(User).AnyAsync(r => r.Id == fromRunId, ct))
            return NotFound();
        var runs = await db.VisibleRuns(User).Where(r => r.Id == id || r.Id == fromRunId).ToListAsync(ct);
        var diff = await service.DiffAsync(fromRunId, id, (page - 1) * pageSize, pageSize, ct);
        var different = runs.Any(r => r.Status != AuditRunStatus.Completed || r.ErrorMessage != null)
            || runs.Select(r => (r.SiteId, r.Culture)).Distinct().Count() > 1
            || diff.DifferentAreas;
        return new AuditDiffDto(fromRunId, id, diff.NewIssues, diff.ResolvedIssues, diff.PersistentIssues, diff.Entries)
        {
            Unverified = diff.Unverified,
            OutOfScope = diff.OutOfScope,
            NotApplicable = diff.NotApplicable,
            WithoutBaseline = diff.WithoutBaseline,
            TotalEntries = diff.TotalEntries, DifferentScopes = different,
            ConfigurationWarning = diff.ConfigurationWarning, FromScoreVersion = diff.FromScoreVersion,
            ToScoreVersion = diff.ToScoreVersion
        };
    }

    [HttpPost("~/umbraco/management/api/v1/seogeoaudit/page/{documentId}")]
    [Authorize(Policy = SeoGeoAuditPermissions.Run)]
    [Authorize(Policy = SeoGeoAuditPermissions.Read)]
    public async Task<IActionResult> AuditPage(string documentId, [FromQuery] string? culture,
        [FromServices] IUmbracoContextFactory contexts, CancellationToken ct, [FromQuery] bool background = false)
    {
        ct.ThrowIfCancellationRequested();
        using var reference = contexts.EnsureUmbracoContext();
        if (reference.UmbracoContext.Content is not { } cache) return NotFound();

        var page = int.TryParse(documentId, out var id) && id > 0
            ? await cache.GetByIdAsync(id)
            : Guid.TryParse(documentId, out var key) ? await cache.GetByIdAsync(key) : null;
        if (page is null) return NotFound();
        if (!User.CanAudit(page)) return Forbid();

        culture = string.IsNullOrWhiteSpace(culture)
            ? page.Cultures.Keys.FirstOrDefault() ?? System.Globalization.CultureInfo.CurrentUICulture.Name
            : culture.Trim();
        try
        {
            var mode = Request.Query["mode"].ToString().ToLowerInvariant();
            if (mode is not ("" or "quick" or "complete")) return BadRequest("Invalid page audit mode.");
            PageAuditResult result;
            if (service is SeoGeoAuditService pages && (background || mode == "quick"))
            {
                var target = await pages.ResolvePageAsync(page.Id, culture, ct) with { Quick = mode == "quick" };
                if (background) return await StartPageAsync(target, ct);
                result = await pages.AuditPageAsync(target, null, null, ct);
            }
            else if (mode == "quick") return BadRequest("Quick audits are unavailable.");
            else result = await service.AuditPageAsync(page.Id, culture, ct);
            var metrics = result.Results.FirstOrDefault() is { } first
                ? await RunMetrics.GetAsync(db, first.AuditRunId, ct) : null;
            if (metrics == null)
            {
                var scoring = new Engine.AuditScoring(HttpContext.RequestServices.GetRequiredService<IAuditCheckRegistry>());
                scoring.Add(result.Results);
                metrics = scoring.Finish();
            }
            var fields = result.Results.FirstOrDefault() is { } sample
                ? await ResultScope.LoadAsync(db, sample.AuditRunId, ct) : [];
            return Ok(new
            {
                Mode = metrics.PageMode, Metrics = metrics, ScoreVersion = metrics.Version, metrics.Overall.HasScore, metrics.Overall.Coverage,
                ErrorChecks = metrics.Overall.Errors, SkippedChecks = metrics.Overall.Skipped,
                result.DocumentId, result.Culture, result.Url, result.AuditedAtUtc, result.HealthScore,
                Results = result.Results.Select(row => RunResultDto.From(row, User.CanEdit(page.Id) ? fields.GetValueOrDefault(row.Id)?.EditorField : null, true) with
                    { DocumentKey = page.Key, EditorVariant = page.ContentType.VariesByCulture() ? result.Culture : "invariant", Culture = result.Culture, Profile = fields.GetValueOrDefault(row.Id)?.Profile }).ToArray()
            });
        }
        catch (SiteBusyException) { return Conflict("Site audit already running."); }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }

    // Responds when the checks of the page itself are saved. The rest of the audit continues without the request.
    private async Task<IActionResult> StartPageAsync(SeoGeoAuditService.PageTarget target, CancellationToken ct)
    {
        var sp = HttpContext.RequestServices;
        if (sp.GetRequiredService<IBackOfficeSecurityAccessor>().BackOfficeSecurity?.CurrentUser is not { } user) return Forbid();
        // An editor who moves on to the next page should not wait for the sitemap checks of the previous one.
        foreach (var previous in sp.GetRequiredService<ActiveAudits>().Values
            .Where(a => a.Owner == user.Id && a.PageSite == target.SiteId).ToArray())
        {
            try { await previous.Stop.CancelAsync(); }
            catch (ObjectDisposedException) { }
            await previous.Finished.Task.WaitAsync(ct);
        }
        var ready = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (factory, log, stopping, owner) = (scopes, logger, lifetime.ApplicationStopping, user.Id);
        using (ExecutionContext.SuppressFlow())
        {
            _ = Task.Run(() => RunPageInScopeAsync(factory, target, ready, log, stopping, owner));
        }
        var id = await ready.Task.WaitAsync(ct);
        return AcceptedAtAction(nameof(Get), new { id }, new RunAuditResponse(id));
    }

    private static async Task RunPageInScopeAsync(IServiceScopeFactory factory, SeoGeoAuditService.PageTarget target,
        TaskCompletionSource<Guid> ready, ILogger logger, CancellationToken stopping, int owner)
    {
        using var progress = new AuditProgress(owner, stopping) { PageSite = target.SiteId };
        ActiveAudits? active = null;
        Guid id = default;
        try
        {
            await using var scope = factory.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<RunState>().Progress = progress;
            active = scope.ServiceProvider.GetRequiredService<ActiveAudits>();
            var audit = (SeoGeoAuditService)scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>();
            await audit.AuditPageAsync(target, run => active[id = run] = progress, run => ready.TrySetResult(run), progress.Stop.Token);
        }
        catch (Exception ex)
        {
            // Before the first results the waiting request reports the failure.
            if (!ready.TrySetException(ex) && !progress.Stop.IsCancellationRequested)
                logger.LogError(ex, "Background page audit {RunId} failed", id);
        }
        finally
        {
            active?.TryRemove(id, out _);
            progress.Finished.TrySetResult();
        }
    }

    [HttpPost]
    [Authorize(Policy = SeoGeoAuditPermissions.Run)]
    public async Task<ActionResult<RunAuditResponse>> Start(RunAuditRequest request, CancellationToken ct,
        [FromServices] IAuditCheckRegistry registry)
    {
        if (!User.HasSite(request.SiteId) || !request.Full && !User.IsInRole("admin")) return Forbid();
        if (request.Full && request.SiteId is int selected)
        {
            var sites = await SiteDiscovery.ReadAsync(HttpContext.RequestServices, ct);
            var site = sites.FirstOrDefault(x => x.Id == selected);
            if (site == null) return BadRequest("Unknown audit site.");
            if (!site.Roots.All(root => User.HasSite(root.Id))) return Forbid();
        }
        var unknown = request.OnlyChecks?.Where(id => string.IsNullOrWhiteSpace(id) || registry.GetById(id) == null)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (unknown is { Length: > 0 }) return BadRequest(new { unknownChecks = unknown });
        var options = new AuditOptions
        {
            SiteId = request.SiteId, Culture = request.Culture, Full = request.Full,
            IncludePerformance = request.IncludePerformance, IncludeGeo = request.IncludeGeo,
            OnlyChecks = request.OnlyChecks, Trigger = AuditTrigger.Api
        };
        if (HttpContext.RequestServices.GetRequiredService<IBackOfficeSecurityAccessor>().BackOfficeSecurity?.CurrentUser is not { } user)
            return Forbid();
        var owner = user.Id;
        var started = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
        var factory = scopes;
        var stopping = lifetime.ApplicationStopping;
        var log = logger;
        using (ExecutionContext.SuppressFlow())
        {
            _ = Task.Run(() => RunInScopeAsync(factory, options, started, log, stopping, owner));
        }

        Guid id;
        try { id = await started.Task.WaitAsync(ct); }
        catch (SiteBusyException) { return Conflict("Site audit already running."); }
        return id == Guid.Empty ? Problem("Audit could not start.", statusCode: 503)
            : AcceptedAtAction(nameof(Get), new { id }, new RunAuditResponse(id));
    }

    private static async Task RunInScopeAsync(IServiceScopeFactory factory, AuditOptions options,
        TaskCompletionSource<Guid> started, ILogger logger, CancellationToken stopping, int owner)
    {
        using var progress = new AuditProgress(owner, stopping);
        ActiveAudits? active = null;
        Guid id = default;
        try
        {
            await using var scope = factory.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
            scope.ServiceProvider.GetRequiredService<RunState>().Progress = progress;
            active = scope.ServiceProvider.GetRequiredService<ActiveAudits>();
            var audit = scope.ServiceProvider.GetRequiredService<ISeoGeoAuditService>();

            // The runner assigns the ID internally. Signal only after its first insert succeeds.
            void OnSaved(object? sender, SavedChangesEventArgs args)
            {
                var run = database.AuditRuns.Local.FirstOrDefault(r => r.Status == AuditRunStatus.Running);
                if (run is null) return;
                database.SavedChanges -= OnSaved;
                id = run.Id;
                active[id] = progress;
                started.TrySetResult(id);
            }

            database.SavedChanges += OnSaved;
            var completed = await audit.RunAsync(options, progress.Stop.Token);
            started.TrySetResult(completed.Id);
        }
        catch (OperationCanceledException) when (progress.Stop.IsCancellationRequested) { started.TrySetResult(id); }
        catch (SiteBusyException ex) { started.TrySetException(ex); }
        catch (Exception ex)
        {
            started.TrySetResult(Guid.Empty);
            logger.LogError(ex, "Background SEO/GEO audit {RunId} failed", id);
        }
        finally { active?.TryRemove(id, out _); }
    }
}
