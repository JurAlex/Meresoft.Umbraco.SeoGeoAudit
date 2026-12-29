using Microsoft.Extensions.Caching.Memory;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

/// <summary>One audit owns the transport and derived indexes. Disposable response objects never enter the cache.</summary>
public sealed class AuditRunCache : IDisposable
{
    private readonly HttpClient transport;

    public AuditRunCache(HttpClient transport)
    {
        this.transport = transport;
        Pages = new(transport);
        Links = new(Pages);
    }

    internal PageContentCache Pages { get; }
    internal LinkProbes Links { get; }
    internal BoundedCache<Checks.Technical.CanonicalTarget> Canonicals { get; } = new(8 << 20);

    /// <summary>Null outside an audit run.</summary>
    internal RunScope? Scope { get; set; }
    internal BoundedCache<Checks.Performance.PsiResult> Metrics { get; } = new(4 << 20);
    internal BoundedCache<string[]> Maps { get; } = new(8 << 20);
    internal BoundedCache<DuplicateContentIndex> Indexes { get; } = new(128 << 20);
    internal BoundedCache<NoindexCache.Fact> Noindex { get; } = new(4 << 20);

    public HttpClient Client(string culture, bool follow = true) => new AuditClient(this, culture, follow)
    {
        BaseAddress = transport.BaseAddress
    };

    public void Dispose()
    {
        Metrics.Dispose();
        Indexes.Dispose();
        Noindex.Dispose();
        Maps.Dispose();
        Canonicals.Dispose();
        Links.Dispose();
        Scope?.Dispose();
        Pages.Dispose();
        transport.Dispose();
    }
}

internal sealed class AuditClient(AuditRunCache owner, string culture, bool follow)
    : HttpClient(new PageContentCache.Handler(owner.Pages, culture, follow))
{
    internal AuditRunCache Cache => owner;
}

// Active loads are shared independently of admission to the bounded result cache.
internal sealed class BoundedCache<T>(long bytes) : IDisposable where T : class
{
    private long hits;
    internal long Hits => Interlocked.Read(ref hits);

    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = bytes });
    private readonly Dictionary<object, TaskCompletionSource<T>> loading = new();

    internal void Set(object key, T value, long weight) =>
        cache.Set(key, value, new MemoryCacheEntryOptions().SetSize(weight));

    internal async Task<T> GetAsync(object key, Func<Task<T>> load, Func<T, long> size, CancellationToken ct)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            TaskCompletionSource<T> pending;
            bool owner;
            lock (loading)
            {
                if (cache.TryGetValue<T>(key, out var item))
                {
                    Interlocked.Increment(ref hits);
                    return item!;
                }
                owner = !loading.TryGetValue(key, out pending!);
                if (owner)
                    loading.Add(key, pending = new(TaskCreationOptions.RunContinuationsAsynchronously));
            }

            if (!owner)
            {
                try
                {
                    var shared = await pending.Task.WaitAsync(ct);
                    Interlocked.Increment(ref hits);
                    return shared;
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    // The initiating caller timed out. Retry with this caller's own loader and token.
                    continue;
                }
            }

            try
            {
                var value = await load();
                ct.ThrowIfCancellationRequested();
                var weight = size(value);
                if (weight > 0) Set(key, value, weight);
                pending.SetResult(value);
            }
            catch (OperationCanceledException ex)
            {
                pending.SetCanceled(ex.CancellationToken);
            }
            catch (Exception ex)
            {
                pending.SetException(ex);
            }
            finally
            {
                lock (loading) loading.Remove(key);
            }
            return await pending.Task;
        }
    }

    public void Dispose() => cache.Dispose();
}
