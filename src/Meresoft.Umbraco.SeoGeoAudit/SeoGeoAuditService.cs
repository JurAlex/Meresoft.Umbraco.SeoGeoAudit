using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Meresoft.Umbraco.SeoGeoAudit.Reporting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.Routing;
using Umbraco.Cms.Core.Web;
using Umbraco.Extensions;

namespace Meresoft.Umbraco.SeoGeoAudit;

/// <summary>Coordinates audit execution, comparisons, page checks and exports.</summary>
public sealed class SeoGeoAuditService(AuditRunner runner, IAuditRunRepository runs,
    ICheckResultRepository results, Crawler crawler, IAuditCheckRegistry registry,
    IReportingService reports, IServiceProvider services) : ISeoGeoAuditService
{
    public Task<AuditRun> RunAsync(AuditOptions options, CancellationToken ct = default) =>
        runner.RunAsync(options, ct);

    public Task<AuditRun?> GetRunAsync(Guid runId, CancellationToken ct = default) =>
        runs.GetAsync(runId, ct);

    public Task<IReadOnlyList<AuditRun>> GetRecentRunsAsync(int siteId, int limit = 20, CancellationToken ct = default) =>
        runs.GetRecentAsync(siteId, limit, ct);

    public Task<AutoFixResult> ApplyFixAsync(Guid checkResultId, int userId, CancellationToken ct = default) =>
        ct.IsCancellationRequested ? Task.FromCanceled<AutoFixResult>(ct)
            : Task.FromResult(AutoFixResult.Fail("Automatic changes are unavailable. Review the recommendation.", "not_supported"));

    public Task<Stream> ExportAsync(Guid runId, ExportFormat format, CancellationToken ct = default) =>
        reports.ExportAsync(runId, format, ct);

    public async Task<AuditDiff> DiffAsync(Guid fromRunId, Guid toRunId, CancellationToken ct = default)
    {
        var db = services.GetService<AuditDbContext>();
        var scopes = await ResultScope.LoadAsync(db, fromRunId, ct);
        foreach (var pair in await ResultScope.LoadAsync(db, toRunId, ct)) scopes[pair.Key] = pair.Value;
        Dictionary<(string CheckId, string? PageUrl, int? DocumentId, int? SiteId, string? Culture), AuditStatus>
            Index(IEnumerable<AuditRunCheckResult> rows) =>
            rows.GroupBy(r => (r.CheckId, r.PageUrl, r.DocumentId,
                scopes.GetValueOrDefault(r.Id)?.SiteId, scopes.GetValueOrDefault(r.Id)?.Culture)).ToDictionary(g => g.Key,
                g => g.Any(r => r.Status == AuditStatus.Failed) ? AuditStatus.Failed : g.First().Status);

        var previous = Index(await results.GetByRunAsync(fromRunId, ct));
        var current = Index(await results.GetByRunAsync(toRunId, ct));
        var entries = new List<DiffEntry>();
        int added = 0, resolved = 0, persistent = 0;
        foreach (var key in previous.Keys.Union(current.Keys))
        {
            ct.ThrowIfCancellationRequested();
            var before = previous.GetValueOrDefault(key, AuditStatus.Skipped);
            var after = current.GetValueOrDefault(key, AuditStatus.Skipped);
            // A check that lost its subject was not fixed.
            if (after == AuditStatus.NotApplicable) continue;
            if (before == AuditStatus.Failed && after == AuditStatus.Failed) persistent++;
            else if (before == AuditStatus.Failed) resolved++;
            else if (after == AuditStatus.Failed) added++;
            else continue;

            entries.Add(new DiffEntry
            {
                CheckId = key.CheckId,
                PageUrl = key.Culture == null ? key.PageUrl
                    : $"{key.PageUrl}#site={key.SiteId}&document={key.DocumentId}&culture={Uri.EscapeDataString(key.Culture)}",
                PreviousStatus = before, CurrentStatus = after
            });
        }
        return new AuditDiff
        {
            FromRunId = fromRunId, ToRunId = toRunId, NewIssues = added,
            ResolvedIssues = resolved, PersistentIssues = persistent, Entries = entries
        };
    }

    // Site markup belongs to the home page of the document's site.
    private async Task<string?> HomeUrlAsync(IPublishedContent page, string culture, IUmbracoContext umbraco)
    {
        if (umbraco.Content == null ||
            await umbraco.Content.GetByIdAsync(Security.AuditAccess.Root(page)) is not { } root || !root.IsPublished(culture)) return null;
        var url = root.Url(services.GetRequiredService<IPublishedUrlProvider>(), culture, UrlMode.Absolute);
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is ("http" or "https") ? url : null;
    }

    /// <summary>
    /// Addresses of one page audit. Umbraco may derive them from the current request, so a background audit
    /// receives them from the request that started it.
    /// </summary>
    internal sealed record PageTarget(int DocumentId, string Culture, string Url, string HomeUrl, int SiteId);

    internal async Task<PageTarget> ResolvePageAsync(int documentId, string culture, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var reference = services.GetRequiredService<IUmbracoContextFactory>().EnsureUmbracoContext();
        var (page, url) = await SinglePageCrawler.FindAsync(documentId, culture, reference.UmbracoContext, services, ct);
        return new PageTarget(documentId, culture, url, await HomeUrlAsync(page, culture, reference.UmbracoContext) ?? url,
            await SiteDiscovery.ForPageAsync(services, page, ct));
    }

    public async Task<PageAuditResult> AuditPageAsync(int documentId, string culture, CancellationToken ct = default) =>
        await AuditPageAsync(await ResolvePageAsync(documentId, culture, ct), null, null, ct);

    /// <summary>Audits one page in two stages: the page itself, then the checks that depend on the size of the site.</summary>
    /// <param name="target">Page and addresses.</param>
    /// <param name="created">Receives the run ID after the first save.</param>
    /// <param name="firstStageSaved">Receives the run ID when the results of the first stage can be read.</param>
    /// <param name="ct">Cancels the audit. Results of a completed stage remain stored.</param>
    internal async Task<PageAuditResult> AuditPageAsync(PageTarget target, Action<Guid>? created,
        Action<Guid>? firstStageSaved, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (documentId, culture) = (target.DocumentId, target.Culture);
        using var reference = services.GetRequiredService<IUmbracoContextFactory>().EnsureUmbracoContext();
        var options = services.GetRequiredService<IOptions<SeoGeoAuditOptions>>().Value;
        using var cache = new AuditRunCache(services.GetRequiredService<IHttpClientFactory>().CreateClient("SeoGeoAudit"));
        var ctx = await crawler.CrawlSinglePageAsync(cache, target, reference.UmbracoContext, services, options, ct);
        using var http = ctx.Http;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromMinutes(options.Engine.AuditTimeoutMinutes));
        var run = new AuditRun
        {
            Id = Guid.NewGuid(), StartedAtUtc = DateTime.UtcNow, Culture = culture,
            Status = AuditRunStatus.Running, Trigger = AuditTrigger.Manual,
            SiteId = target.SiteId
        };
        using var lease = services.GetService<Security.SiteRunGate>()?.Enter(run.SiteId);
        var scoring = new AuditScoring(registry);
        RunMetrics.Apply(services.GetService<AuditDbContext>(), run, scoring.Finish());
        RunMetrics.MarkScope(services.GetService<AuditDbContext>(), run, false);
        await runs.CreateAsync(run, ct);
        created?.Invoke(run.Id);
        try
        {
            var profile = (services.GetService<DocumentProfiles>()?.Current ?? new ProfileSet(new Configuration.ProfileOptions()))
                .For(ctx.Page?.ContentType.Alias);
            ctx = ctx.With(ctx.Url, profile.Limits(ctx.Thresholds));
            var home = ctx.With(target.HomeUrl, ctx.Thresholds);
            var errors = new CheckErrorLog(services.GetService<ILogger<SeoGeoAuditService>>(), run.Id);
            var checks = registry.GetAll().Where(c => CheckScopes.For(c.Id) != CheckScope.Installation).ToArray();
            var rows = new AuditRunCheckResult[checks.Length];
            var progress = services.GetService<AuditDbContext>()?.Progress;
            if (progress != null) progress.PlannedChecks = checks.Length;

            async Task<AuditRunCheckResult> ExecuteAsync(IAuditCheck check)
            {
                deadline.Token.ThrowIfCancellationRequested();
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
                timeout.CancelAfter(TimeSpan.FromMinutes(options.Engine.CheckTimeoutMinutes));
                CheckResult outcome;
                try
                {
                    outcome = profile.Exclude.Contains(check.Id) ? CheckResult.NotApplicable(profile.Reason)
                        : await check.ExecuteAsync(CheckScopes.ReadsHomePage(check.Id) ? home : ctx, timeout.Token);
                }
                catch (OperationCanceledException) when (!deadline.IsCancellationRequested)
                {
                    outcome = CheckResult.Error("timeout");
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    outcome = CheckResult.Error(ex);
                }
                errors.Report(check.Id, ctx.Url, outcome.Exception);
                return new AuditRunCheckResult
                {
                    Id = Guid.NewGuid(), AuditRunId = run.Id, DocumentId = documentId, PageUrl = ctx.Url,
                    CheckId = check.Id, Category = check.Category, Severity = check.Severity,
                    Status = outcome.Status, Message = outcome.Message, DetailsJson = outcome.DetailsJson,
                    DurationMs = outcome.DurationMs
                };
            }

            async Task RunStageAsync(bool deferred)
            {
                // The duplicate index leaves behind what the indexability check needs, but not the other way round.
                // Running that check last saves a second download of the sitemap. Rows keep the catalog order.
                var stage = Enumerable.Range(0, checks.Length).Where(i => CheckScopes.Deferred(checks[i].Id) == deferred)
                    .OrderBy(i => checks[i].Id == "tech.sitemap.index-bloat").ToArray();
                foreach (var i in stage)
                {
                    rows[i] = await ExecuteAsync(checks[i]);
                    if (progress != null) Interlocked.Increment(ref progress.ProcessedChecks);
                }
                deadline.Token.ThrowIfCancellationRequested();
                if (services.GetService<AuditDbContext>() is { } db)
                {
                    var root = Security.AuditAccess.Root(ctx.Page!);
                    foreach (var row in stage.Select(i => rows[i]))
                    {
                        var field = row.Status == AuditStatus.Failed
                            ? await FindingClassification.EditorFieldAsync(ctx, row.CheckId, deadline.Token) : null;
                        db.Add(new ResultScope(row.Id, run.Id, target.SiteId, culture)
                        {
                            SourceRootId = root, EditorField = field, Profile = CheckScopes.IsPage(row.CheckId) ? profile.Name : null
                        });
                    }
                }
                await results.BulkInsertAsync(stage.Order().Select(i => rows[i]), ct);
            }

            await RunStageAsync(false);
            firstStageSaved?.Invoke(run.Id);
            await RunStageAsync(true);
            scoring.Add(rows);
            RunMetrics.Apply(services.GetService<AuditDbContext>(), run, scoring.Finish());
            run.Status = AuditRunStatus.Completed;
            run.FinishedAtUtc = DateTime.UtcNow;
            await runs.UpdateAsync(run, ct);
            return new PageAuditResult
            {
                DocumentId = documentId, Culture = culture, Url = ctx.Url, AuditedAtUtc = run.FinishedAtUtc.Value,
                Results = rows, HealthScore = run.HealthScore
            };
        }
        catch (Exception ex)
        {
            run.Status = ct.IsCancellationRequested ? AuditRunStatus.Cancelled : AuditRunStatus.Failed;
            run.FinishedAtUtc = DateTime.UtcNow;
            run.ErrorMessage = ex.GetType().Name;
            if (run.Status == AuditRunStatus.Failed)
                services.GetService<ILogger<SeoGeoAuditService>>()?.LogError(ex, "Page audit {RunId} failed", run.Id);
            await runs.UpdateAsync(run, CancellationToken.None);
            throw;
        }
    }
}

internal static class AuditContextExtensions
{
    internal static AuditContext With(this AuditContext ctx, string url, IReadOnlyDictionary<string, string> thresholds) => new()
    {
        Page = ctx.Page, Url = url, Culture = ctx.Culture, SiteDomain = ctx.SiteDomain, Http = ctx.Http,
        Services = ctx.Services, Thresholds = thresholds
    };
}

internal static class SinglePageCrawler
{
    internal static async Task<(IPublishedContent Page, string Url)> FindAsync(int documentId, string culture,
        IUmbracoContext umbraco, IServiceProvider services, CancellationToken ct)
    {
        var page = await PageAsync(documentId, culture, umbraco, ct);
        var url = page.Url(services.GetRequiredService<IPublishedUrlProvider>(), culture, UrlMode.Absolute);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            throw new InvalidOperationException($"Document {documentId} has no public URL.");
        return (page, url);
    }

    private static async Task<IPublishedContent> PageAsync(int documentId, string culture, IUmbracoContext umbraco, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (umbraco.Content is not { } cache || await cache.GetByIdAsync(documentId) is not { } page ||
            !page.IsPublished(culture))
            throw new KeyNotFoundException($"Published document {documentId} not found for {culture}.");
        ct.ThrowIfCancellationRequested();
        return page;
    }

    internal static async Task<AuditContext> CrawlSinglePageAsync(this Crawler crawler, AuditRunCache runCache,
        SeoGeoAuditService.PageTarget target, IUmbracoContext umbraco, IServiceProvider services, SeoGeoAuditOptions options, CancellationToken ct) => new()
    {
        Page = await PageAsync(target.DocumentId, target.Culture, umbraco, ct), Url = target.Url, Culture = target.Culture,
        SiteDomain = new Uri(target.Url).GetLeftPart(UriPartial.Authority),
        Services = services, Thresholds = AuditRunner.BuildThresholds(options), Http = runCache.Client(target.Culture)
    };
}
