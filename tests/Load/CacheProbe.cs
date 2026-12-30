using Meresoft.Umbraco.SeoGeoAudit.Engine;

internal sealed class CacheProbe : HttpMessageHandler
{
    private readonly TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int loads;

    internal static async Task RunAsync(bool fill, CancellationToken ct)
    {
        using var probe = new CacheProbe();
        using var cache = new AuditRunCache(new HttpClient(probe));
        using var client = cache.Client("en-US");
        if (fill)
        {
            using var seed = await client.GetAsync("http://127.0.0.1/seed", ct);
            seed.EnsureSuccessStatusCode();
        }
        const string url = "http://127.0.0.1/page";
        var first = client.GetStringAsync(url, ct);
        await probe.started.Task.WaitAsync(ct);
        var second = client.GetStringAsync(url, ct);
        probe.release.TrySetResult();
        var bodies = await Task.WhenAll(first,second);
        Console.WriteLine($"Primed={fill}, simultaneous callers=2, transport requests={probe.loads}");
        if (bodies.Any(body => body != "ok") || probe.loads != 1) Environment.ExitCode = 1;
    }

    // A follower that arrives after the shared task has finished must use the stored response.
    internal static async Task SequentialAsync(CancellationToken ct)
    {
        using var probe = new CacheProbe();
        using var cache = new AuditRunCache(new HttpClient(probe));
        using var client = cache.Client("en-US");
        using var seed = await client.GetAsync("http://127.0.0.1/seed", ct);
        seed.EnsureSuccessStatusCode();
        probe.release.TrySetResult();
        for (var i = 0; i < 2; i++)
            if (await client.GetStringAsync("http://127.0.0.1/page", ct) != "ok")
                throw new InvalidOperationException("Unexpected cached body");
        Console.WriteLine($"Primed=True, sequential callers=2, transport requests={probe.loads}");
        if (probe.loads != 1) Environment.ExitCode = 1;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        // Fill exactly the 32 MiB response budget including the 4 KiB entry overhead.
        if (request.RequestUri!.AbsolutePath == "/seed")
            return new() { Content = new ByteArrayContent(new byte[(32 << 20) - 4096]) };
        Interlocked.Increment(ref loads);
        started.TrySetResult();
        await release.Task.WaitAsync(ct);
        return new() { Content = new StringContent("ok") };
    }
}
