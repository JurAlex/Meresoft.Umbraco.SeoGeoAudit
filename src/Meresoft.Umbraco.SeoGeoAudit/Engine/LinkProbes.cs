using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using System.Diagnostics;
using System.Net.Sockets;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

/// <summary>Remembers how linked addresses answered. Pages stay in their own cache, so links cannot push them out.</summary>
internal sealed class LinkProbes(PageContentCache pages) : IDisposable
{
    internal enum State { Opens, Broken, Unknown }
    internal sealed record Link(State State, string? Problem, Uri Final, string? Type = null);

    /// <summary>Status 0 means that the address did not answer, -1 that it was not asked and -2 that its host does not exist.</summary>
    internal sealed record Answer(int Status, Uri? Location, string? Type = null);

    /// <summary>The probes of the current audit run. Outside a run there is nothing to share.</summary>
    internal readonly struct Shared : IDisposable
    {
        private readonly PageContentCache? pages;
        internal LinkProbes Links { get; }

        internal Shared(AuditContext ctx)
        {
            pages = ctx.Http is AuditClient ? null : new PageContentCache(ctx.Http);
            Links = pages == null ? ((AuditClient)ctx.Http).Cache.Links : new LinkProbes(pages);
        }

        public void Dispose()
        {
            if (pages == null) return;
            Links.Dispose();
            pages.Dispose();
        }
    }

    private const int MaxHops = 20;
    private const int NoHost = -2;
    private static readonly TimeSpan ExternalTimeout = TimeSpan.FromSeconds(15);
    private volatile bool online;
    internal SeoGeoAuditOptions.EngineOptions Budget { get; set; } = new();
    private readonly HashSet<string> targets = new(StringComparer.Ordinal);

    internal bool Reserve(Uri address)
    {
        if (pages.Signals.State(address.AbsoluteUri) is PageState.Indexable or PageState.Noindex) return true;
        lock (targets)
        {
            if (targets.Contains(address.AbsoluteUri)) return true;
            return targets.Count < Budget.MaxLinkTargetsPerRun && targets.Add(address.AbsoluteUri);
        }
    }

    private readonly BoundedCache<Answer> answers = new(64 << 20);
    private readonly long started = Stopwatch.GetTimestamp();
    private TimeSpan run = TimeSpan.MaxValue, check = TimeSpan.MaxValue;

    /// <summary>Links may use three quarters of the time, so that they cannot fail the audit or the check.</summary>
    internal void Limit(TimeSpan auditTimeout, TimeSpan checkTimeout) => (run, check) = (auditTimeout * 0.75, checkTimeout * 0.75);

    /// <summary>Starts the time of one check. The result tells when to stop requesting new addresses.</summary>
    internal Func<bool> Start()
    {
        var begun = Stopwatch.GetTimestamp();
        return () => Stopwatch.GetElapsedTime(started) >= run || Stopwatch.GetElapsedTime(begun) >= check;
    }

    internal async Task<Link> OpenAsync(Uri address, string culture, Func<bool> late, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // A page that the audit has already read needs no request.
        if (pages.Signals.State(address.AbsoluteUri) is PageState.Indexable or PageState.Noindex) return new(State.Opens, null, address);
        var link = await FollowAsync(address, HttpMethod.Head, culture, late, ct);
        // Some servers reject HEAD.
        return link.State == State.Broken ? await FollowAsync(address, HttpMethod.Get, culture, late, ct) : link;
    }

    /// <summary>Opens an image or another file to learn its type. Only the headers are read.</summary>
    internal Task<Link> FileAsync(Uri address, bool external, string culture, Func<bool> late, CancellationToken ct) =>
        external ? FollowExternalAsync(address, HttpMethod.Get, culture, late, ct) : FollowAsync(address, HttpMethod.Get, culture, late, ct);

    /// <summary>
    /// Opens an address of another site. Sites often refuse automated requests, so only an answer
    /// that the page does not exist counts as broken.
    /// </summary>
    internal async Task<Link> OpenExternalAsync(Uri address, string culture, Func<bool> late, CancellationToken ct)
    {
        var link = await FollowExternalAsync(address, HttpMethod.Head, culture, late, ct);
        return link.State == State.Opens || link.Problem == null && late() ? link : await FollowExternalAsync(address, HttpMethod.Get, culture, late, ct);
    }

    private async Task<Link> FollowExternalAsync(Uri address, HttpMethod method, string culture, Func<bool> late, CancellationToken ct)
    {
        var uri = address;
        for (var hop = 0; hop <= MaxHops; hop++)
        {
            var answer = await AskAsync(uri, method, culture, late, ct, ExternalTimeout);
            // Without another answer the server itself may have no access to the internet.
            if (answer.Status == NoHost) return online ? new(State.Broken, "domain not found", uri) : new(State.Unknown, null, uri);
            if (answer.Status > 0) online = true;
            if (answer.Status is 404 or 410) return new(State.Broken, $"HTTP {answer.Status}", uri);
            if (answer.Status is <= 0 or >= 400) return new(State.Unknown, null, uri);
            if (answer.Location is not { Scheme: "http" or "https" } next) return new(State.Opens, null, uri, answer.Type);
            uri = next;
        }
        return new(State.Unknown, null, address);
    }

    private async Task<Link> FollowAsync(Uri address, HttpMethod method, string culture, Func<bool> late, CancellationToken ct)
    {
        var uri = address;
        HashSet<string>? visited = null;
        for (var hop = 0; ; hop++)
        {
            ct.ThrowIfCancellationRequested();
            if (!Reserve(uri)) return new(State.Unknown, null, uri);
            var answer = await AskAsync(uri, method, culture, late, ct);
            if (answer.Status is <= 0 or 429) return new(State.Unknown, null, uri);
            // The address exists but needs a sign-in.
            if (answer.Status is 401 or 403) return new(State.Opens, null, uri);
            if (answer.Status >= 400) return new(State.Broken, $"HTTP {answer.Status}", uri);
            // Links to other sites have their own check.
            if (answer.Location is not { } next || next.Authority != uri.Authority || next.Scheme is not ("http" or "https"))
                return new(State.Opens, null, uri, answer.Type);
            visited ??= new(StringComparer.Ordinal) { address.AbsoluteUri };
            uri = new Uri(RunScope.WithoutFragment(next));
            if (!visited.Add(uri.AbsoluteUri)) return new(State.Broken, "redirect loop", address);
            if (hop >= Budget.MaxLinkRedirects) return new(State.Unknown, null, uri);
        }
    }

    private Task<Answer> AskAsync(Uri uri, HttpMethod method, string culture, Func<bool> late, CancellationToken ct, TimeSpan? timeout = null) =>
        answers.GetAsync((uri.AbsoluteUri, method), async () =>
        {
            if (late()) return new Answer(-1, null);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            if (timeout is { } most) limit.CancelAfter(most);
            try
            {
                return await pages.AskAsync(uri, culture, method, limit.Token);
            }
            catch (HttpRequestException ex) when (ex.InnerException is SocketException { SocketErrorCode: SocketError.HostNotFound })
            {
                return new Answer(NoHost, null);
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                // Remembered as well. Otherwise every page would wait for the same address again.
                return new Answer(0, null);
            }
        }, answer => answer.Status == -1 ? 0 : 256 + 2 * uri.AbsoluteUri.Length, ct);

    public void Dispose() => answers.Dispose();
}
