using Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;
using System.Diagnostics;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

/// <summary>Remembers how linked addresses answered. Pages stay in their own cache, so links cannot push them out.</summary>
internal sealed class LinkProbes(PageContentCache pages) : IDisposable
{
    internal enum State { Opens, Broken, Unknown }
    internal sealed record Link(State State, string? Problem, Uri Final);

    /// <summary>Status 0 means that the address did not answer, -1 that it was not asked.</summary>
    internal sealed record Answer(int Status, Uri? Location);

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
            // Other sites are never requested.
            if (answer.Location is not { } next || next.Authority != uri.Authority || next.Scheme is not ("http" or "https"))
                return new(State.Opens, null, uri);
            visited ??= new(StringComparer.Ordinal) { address.AbsoluteUri };
            uri = new Uri(RunScope.WithoutFragment(next));
            if (!visited.Add(uri.AbsoluteUri)) return new(State.Broken, "redirect loop", address);
            if (hop >= Budget.MaxLinkRedirects) return new(State.Unknown, null, uri);
        }
    }

    private Task<Answer> AskAsync(Uri uri, HttpMethod method, string culture, Func<bool> late, CancellationToken ct) =>
        answers.GetAsync((uri.AbsoluteUri, method), async () =>
        {
            if (late()) return new Answer(-1, null);
            try
            {
                return await pages.AskAsync(uri, culture, method, ct);
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                // Remembered as well. Otherwise every page would wait for the same address again.
                return new Answer(0, null);
            }
        }, answer => answer.Status < 0 ? 0 : 256 + 2 * uri.AbsoluteUri.Length, ct);

    public void Dispose() => answers.Dispose();
}
