using Umbraco.Cms.Core.Models.PublishedContent;
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.Web;
using System.Globalization;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.EntityFrameworkCore;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

/// <summary>Executes registered checks with bounded concurrency and persists the run summary.</summary>
public sealed class AuditRunner(
    AuditCheckRegistry registry,
    IAuditRunRepository runs,
    ICheckResultRepository checkResults,
    IHttpClientFactory httpFactory,
    IOptions<SeoGeoAuditOptions> seoOptions,
    ILogger<AuditRunner> logger,
    IServiceProvider services, AuditExecutionState state, AuditDbContext? databaseContext = null)
{
    /// <summary>Creates a runner using the application scope.</summary>
    public AuditRunner(AuditCheckRegistry registry, IAuditRunRepository runs,
        ICheckResultRepository checkResults, IHttpClientFactory httpFactory,
        IOptions<SeoGeoAuditOptions> seoOptions, ILogger<AuditRunner> logger, IServiceProvider services)
        : this(registry, runs, checkResults, httpFactory, seoOptions, logger, services,
            services.GetService<AuditExecutionState>() ?? new(), services.GetService<AuditDbContext>()) { }

    /// <summary>Creates a runner for checks that do not require application services.</summary>
    public AuditRunner(AuditCheckRegistry registry, IAuditRunRepository runs,
        ICheckResultRepository checkResults, IHttpClientFactory httpFactory,
        IOptions<SeoGeoAuditOptions> seoOptions, ILogger<AuditRunner> logger)
        : this(registry, runs, checkResults, httpFactory, seoOptions, logger, Standalone)
    {
    }

    private static readonly IServiceProvider Standalone = new ServiceCollection().BuildServiceProvider();

    /// <summary>Runs selected checks and returns their persisted summary.</summary>
    public async Task<AuditRun> RunAsync(AuditOptions options, CancellationToken ct)
    {
        foreach (var id in options.OnlyChecks ?? [])
            if (CheckScopes.Retired(id) || CheckScopes.Withdrawn(id)) throw new ArgumentException($"Unsupported check ID: {id}", nameof(options));
        using var lease = services.GetService<Security.SiteRunGate>()?.Enter(options.Full ? options.SiteId : null);
        var profiles = services.GetService<DocumentProfiles>()?.Current ?? new ProfileSet(new Configuration.ProfileOptions());
        var seo = seoOptions.Value;
        var parallelism = options.MaxDegreeOfParallelism ?? seo.Engine.MaxDegreeOfParallelism;
        if (parallelism is < 1 or > 16)
            throw new ArgumentOutOfRangeException(nameof(options.MaxDegreeOfParallelism));
        // A zero per-run deadline requests immediate cancellation.
        if (options.CheckTimeoutMinutes is < 0 or > 60)
            throw new ArgumentOutOfRangeException(nameof(options.CheckTimeoutMinutes));
        var timeout = TimeSpan.FromMinutes(options.CheckTimeoutMinutes ?? seo.Engine.CheckTimeoutMinutes);
        var run = new AuditRun
        {
            Id = Guid.NewGuid(),
            StartedAtUtc = DateTime.UtcNow,
            Status = AuditRunStatus.Running,
            Trigger = options.Trigger,
            SiteId = options.Full ? options.SiteId : null,
            Culture = options.Culture
        };

        using var scope = logger.BeginScope("CorrelationId: {CorrelationId}", run.Id);
        var progress = state.Progress;
        var ignored = await IgnoredFindings.SnapshotAsync(databaseContext, run, ct);
        var scoring = new AuditScoring(registry);
        RunMetrics.Apply(databaseContext, run, scoring.Finish(), state.Progress);
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var pages = 0;
        AuditRunCache? observed = null;
        var errors = new CheckErrorLog(logger, run.Id);
        RunMetrics.MarkScope(databaseContext, run, options.Full);
        await runs.CreateAsync(run, ct);
        logger.LogInformation("Audit {RunId} started by {Trigger}", run.Id, run.Trigger);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            if (seo.Engine.AuditTimeoutMinutes == 0) await deadline.CancelAsync();
            else deadline.CancelAfter(TimeSpan.FromMinutes(seo.Engine.AuditTimeoutMinutes));
            var token = deadline.Token;
            var selected = options.OnlyChecks?.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var checks = registry.GetAll().Where(c => selected == null || selected.Contains(c.Id))
                .Where(c => (options.IncludePerformance || c.Category != AuditCategory.Performance)
                    && (options.IncludeGeo || c.Category != AuditCategory.Geo)).ToList();
            var thresholds = BuildThresholds(seo);
            scoring.ConfigurationFingerprint = AuditConfiguration.Capture(checks, profiles, thresholds, seo, ignored: ignored.Ids);
            using var cache = observed = new AuditRunCache(httpFactory.CreateClient("SeoGeoAudit"));
            cache.Links.Budget = seo.Engine;
            cache.Links.Limit(TimeSpan.FromMinutes(seo.Engine.AuditTimeoutMinutes), timeout);
            var evaluated = checks.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
            cache.Scope = new RunScope(evaluated.Contains, profiles.For, async (add, visit) =>
            {
                if (!options.Full) return;
                await services.GetRequiredService<Crawler>().CrawlAsync(options, target =>
                {
                    add(target.Page, target.Url);
                    return Task.CompletedTask;
                }, visit);
            });
            var blockers = new SiteBlockers(cache, timeout);
            var batch = new List<Work>(500);
            var parallel = new ParallelOptions { MaxDegreeOfParallelism = parallelism, CancellationToken = token };

            // A run is limited as a whole only when none of its sites is open to search.
            void Limit(IReadOnlyList<ScoreBlocker> found, int sites)
            {
                scoring.Limit(found, found.Where(b => !b.Possible).Select(b => b.SiteId).Distinct().Count() == sites);
                foreach (var ((site, _), score) in state.SiteScores)
                    score.Limit(found.Where(b => b.SiteId == site).ToArray(), true);
            }

            async Task FlushAsync()
            {
                if (batch.Count == 0) return;
                var rows = new AuditRunCheckResult[batch.Count];
                try
                {
                    await Parallel.ForEachAsync(Enumerable.Range(0, batch.Count), parallel, async (i, workerToken) =>
                    {
                        var work = batch[i];
                        await using var worker = services.CreateAsyncScope();
                        rows[i] = await ExecuteAsync(work, worker.ServiceProvider, workerToken);
                        work.Completed?.Invoke();
                    });
                }
                catch (OperationCanceledException) when (options.Full && ct.IsCancellationRequested)
                {
                    for (int i = rows.Length - 1; i >= 0; i--)
                        if (rows[i] == null) batch.RemoveAt(i);
                    rows = rows.Where(row => row != null).ToArray();
                }
                if (!ct.IsCancellationRequested || !options.Full) token.ThrowIfCancellationRequested();
                var db = databaseContext;
                var contexts = new List<ResultScope>();
                if (db != null)
                {
                    for (int i = 0; i < batch.Count; i++)
                        if (batch[i].SiteId is int site)
                            contexts.Add(new ResultScope(rows[i].Id, run.Id, site, batch[i].Culture!)
                            { SourceRootId = batch[i].SourceRootId, EditorField = batch[i].EditorField, Profile = batch[i].Profile?.Name,
                                DocumentType = batch[i].DocumentId.HasValue ? batch[i].Page?.ContentType.Alias : null,
                                TemplateId = batch[i].DocumentId.HasValue ? batch[i].Page?.TemplateId : null });
                    db.AddRange(contexts);
                }
                // Finish the bounded write even if the user stopped the next work item.
                if (rows.Length > 0) await checkResults.BulkInsertAsync(rows, options.Full ? CancellationToken.None : ct);
                foreach (var context in contexts) db!.Entry(context).State = EntityState.Detached;
                if (db != null)
                {
                    for (int i = 0; i < batch.Count; i++)
                    {
                        if (batch[i].SiteId is not int site) continue;
                        var key = (site, batch[i].Culture ?? "");
                        if (!state.SiteScores.TryGetValue(key, out var score))
                            state.SiteScores[key] = score = new AuditScoring(registry) { ConfigurationFingerprint = scoring.ConfigurationFingerprint };
                        score.Add([rows[i]]);
                    }
                }
                scoring.Add(rows);
                RunMetrics.Apply(db, run, scoring.Finish(), state.Progress);
                batch.Clear();
                token.ThrowIfCancellationRequested();
            }

            async Task<AuditRunCheckResult> ExecuteAsync(Work work, IServiceProvider sp, CancellationToken workerToken)
            {
                var check = sp.GetService<IAuditCheckRegistry>()?.GetById(work.Check.Id) ?? work.Check;
                using var checkCts = CancellationTokenSource.CreateLinkedTokenSource(workerToken);
                if (timeout == TimeSpan.Zero) await checkCts.CancelAsync();
                else checkCts.CancelAfter(timeout);
                using var http = cache.Client(work.Culture ?? options.Culture ?? "en-US");
                var ctx = new AuditContext
                {
                    Page = work.Page, ProfileName = work.Profile?.Name,
                    Url = work.ReadUrl ?? work.Url ?? http.BaseAddress?.AbsoluteUri ?? string.Empty,
                    SiteDomain = work.Domain ?? http.BaseAddress?.GetLeftPart(UriPartial.Authority) ?? string.Empty,
                    Culture = work.Culture ?? options.Culture ?? "en-US",
                    Http = http, Services = sp, Thresholds = work.Profile?.Limits(thresholds) ?? thresholds
                };
                CheckResult result;
                try
                {
                    checkCts.Token.ThrowIfCancellationRequested();
                    result = work.Profile?.Exclude.Contains(check.Id) == true ? CheckResult.NotApplicable(work.Profile.Reason)
                        : work.SkipReason is { } reason ? CheckResult.Skip(reason)
                        : await check.ExecuteAsync(ctx, checkCts.Token);
                }
                catch (OperationCanceledException) when (!workerToken.IsCancellationRequested)
                {
                    result = CheckResult.Error("timeout");
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    result = CheckResult.Error(ex);
                }
                errors.Report(check.Id, work.Url, result.Exception);
                if (result.Status == AuditStatus.Failed && work.DocumentId.HasValue)
                    work.EditorField = await FindingClassification.EditorFieldAsync(ctx, check.Id, workerToken);
                return new AuditRunCheckResult
                {
                    Id = Guid.NewGuid(), AuditRunId = run.Id, CheckId = check.Id,
                    Category = check.Category, Severity = work.Profile?.Severity(check) ?? check.Severity,
                    DocumentId = work.DocumentId, PageUrl = work.Url,
                    Status = ignored.Apply(result.Status, check.Id, work.SiteId, work.DocumentId, work.Page?.ContentType.Alias), Message = result.Message,
                    DetailsJson = result.DetailsJson, DurationMs = result.DurationMs
                };
            }

            if (options.Full)
            {
                // Keep published content alive through the final partial batch.
                using var reference = services.GetRequiredService<IUmbracoContextFactory>().EnsureUmbracoContext();
                var crawler = services.GetRequiredService<Crawler>();
                var groups = checks.ToLookup(c => CheckScopes.For(c.Id));
                var domains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var roots = new HashSet<(int, string)>();
                var first = true;
                var psi = seo.Integrations.PageSpeedInsights;
                var slots = 0;
                var incomplete = new HashSet<int>();
                var truncated = await crawler.CrawlAsync(options, async target =>
                {
                    pages++;
                    blockers.Track(target.Root.Id, target.Domain, target.Culture, target.Url);
                    var profile = profiles.For(target.Page.ContentType.Alias);
                    if (progress != null) Interlocked.Increment(ref progress.Planned);
                    var psiReason = !psi.Enabled ? "PageSpeed Insights disabled"
                        : ++slots > psi.MaxPagesPerRun ? "PageSpeed Insights page limit reached" : null;
                    void Queue(CheckScope area)
                    {
                        foreach (var check in groups[area])
                        {
                            var work = Work.For(check, area, target);
                            if (check.Id is "perf.lcp" or "perf.inp" or "perf.cls" or "perf.fcp" or "perf.ttfb")
                                work = work with { SkipReason = psiReason };
                            if (area == CheckScope.Page) work = work with { Profile = profile };
                            if (CheckScopes.ReadsHomePage(check.Id)) work = work with { ReadUrl = target.Url };
                            batch.Add(work with { SourceRootId = Security.AuditAccess.Root(target.Page) });
                        }
                    }

                    var before = batch.Count;
                    if (first && options.SiteId == null) Queue(CheckScope.Installation);
                    first = false;
                    if (domains.Add(target.Domain)) Queue(CheckScope.Domain);
                    if (roots.Add((target.Root.Id, target.Domain))) Queue(CheckScope.Root);
                    Queue(CheckScope.Page);
                    if (progress != null)
                    {
                        var remaining = batch.Count - before;
                        if (remaining == 0) Interlocked.Increment(ref progress.Processed);
                        void Finished()
                        {
                            if (Interlocked.Decrement(ref remaining) == 0)
                                Interlocked.Increment(ref progress.Processed);
                        }
                        for (var i = before; i < batch.Count; i++) batch[i] = batch[i] with { Completed = Finished };
                    }
                    if (batch.Count >= 400) await FlushAsync();
                }, token, incomplete);
                if (truncated) run.ErrorMessage = $"Truncated: MaxPagesPerRun={seo.Engine.MaxPagesPerRun}";
                await FlushAsync();
                Limit(await blockers.FinishAsync(token, truncated, options.Culture != null, incomplete), blockers.Sites);
            }
            else
            {
                batch.AddRange(checks.Select(check => new Work(check)));
                await FlushAsync();
            }
            token.ThrowIfCancellationRequested();
            RunMetrics.Apply(databaseContext, run, scoring.Finish(), state.Progress);
            run.FinishedAtUtc = DateTime.UtcNow;
            if (options.Full && databaseContext is { } database)
                database.Entry(run).Property<int?>("ProcessedPages").CurrentValue = pages;
            run.Status = AuditRunStatus.Completed;
            await runs.UpdateAsync(run, ct);
            return run;
        }
        catch (Exception ex)
        {
            run.Status = options.Full && ct.IsCancellationRequested && ex is OperationCanceledException
                ? AuditRunStatus.Cancelled : AuditRunStatus.Failed;
            run.FinishedAtUtc = DateTime.UtcNow;
            RunMetrics.Apply(databaseContext, run, scoring.Finish(), state.Progress);
            run.ErrorMessage = run.Status == AuditRunStatus.Cancelled ? "Audit cancelled. Partial results retained."
                : deadline.IsCancellationRequested && !ct.IsCancellationRequested
                ? "Audit timeout" : ex.GetType().Name;
            // Only the server log receives the exception. The report keeps its type name.
            if (run.Status == AuditRunStatus.Failed) logger.LogError(ex, "Audit {RunId} failed", run.Id);
            try
            {
                await runs.UpdateAsync(run, CancellationToken.None);
            }
            catch (Exception error)
            {
                logger.LogError(error, "Could not persist failed audit {RunId}", run.Id);
            }
            throw;
        }
        finally
        {
            logger.LogInformation("Audit {RunId} {Status} in {DurationMs} ms with {Pages} pages, {Requests} HTTP requests, {CacheHits} cache hits, {Errors} check errors and score {HealthScore}",
                run.Id, run.Status, (long)System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                pages, observed?.Pages.Requests ?? 0, observed?.Pages.Hits ?? 0, scoring.Finish().Overall.Errors, run.HealthScore);
        }
    }

    private sealed record Work(IAuditCheck Check, string? Url = null, string? Domain = null,
        string? Culture = null, IPublishedContent? Page = null, int? DocumentId = null, int? SiteId = null, string? SkipReason = null, Action? Completed = null)
    {
        public string? EditorField { get; set; }
        public int? SourceRootId { get; init; }
        public DocumentProfile? Profile { get; init; }

        // The page a site check reads when its reported URL only identifies the site.
        public string? ReadUrl { get; init; }
        public static Work For(IAuditCheck check, CheckScope area, Crawler.Target target) => area switch
        {
            CheckScope.Installation => new(check),
            CheckScope.Domain => new(check, target.Domain + "/", target.Domain, target.Culture, SiteId: target.Root.Id),
            CheckScope.Root => new(check, $"{target.Domain}/#root-{target.Root.Id}", target.Domain,
                target.Culture, target.Root, SiteId: target.Root.Id),
            CheckScope.Page => new(check, target.Url, target.Domain, target.Culture, target.Page, target.Page.Id, target.Root.Id),
            _ => throw new ArgumentOutOfRangeException(nameof(area))
        };
    }

    internal static IReadOnlyDictionary<string, string> BuildThresholds(SeoGeoAuditOptions seo)
    {
        var t = seo.Thresholds;
        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [nameof(t.TitleLengthMin)] = t.TitleLengthMin.ToString(CultureInfo.InvariantCulture),
            [nameof(t.TitleLengthMax)] = t.TitleLengthMax.ToString(CultureInfo.InvariantCulture),
            [nameof(t.DescriptionLengthMin)] = t.DescriptionLengthMin.ToString(CultureInfo.InvariantCulture),
            [nameof(t.DescriptionLengthMax)] = t.DescriptionLengthMax.ToString(CultureInfo.InvariantCulture),
            [nameof(t.MinContentWords)] = t.MinContentWords.ToString(CultureInfo.InvariantCulture),
            [nameof(t.MinInternalLinks)] = t.MinInternalLinks.ToString(CultureInfo.InvariantCulture),
            [nameof(t.MaxImageSizeKb)] = t.MaxImageSizeKb.ToString(CultureInfo.InvariantCulture),
            [nameof(t.MaxDomSize)] = t.MaxDomSize.ToString(CultureInfo.InvariantCulture),
        }.AsReadOnly();
    }
}
