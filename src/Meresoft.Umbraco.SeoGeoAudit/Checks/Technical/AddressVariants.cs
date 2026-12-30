using Meresoft.Umbraco.SeoGeoAudit.Abstractions;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Checks whether a second address shows a page without naming the main one.</summary>
internal static class AddressVariants
{
    internal enum Answer { MainAddress, Duplicate, Closed }

    internal static async Task<Answer> ReadAsync(AuditContext ctx, Uri variant, CancellationToken ct)
    {
        using var response = await ctx.Http.GetAsync(variant, ct);
        if (!response.IsSuccessStatusCode) return Answer.Closed;
        var final = response.RequestMessage?.RequestUri ?? variant;
        if (!Same(final, variant)) return Answer.MainAddress;
        using var document = TechnicalHelpers.ParseHtml(await response.Content.ReadAsStringAsync(ct));
        var canonical = document.QuerySelector("link[rel~='canonical' i]")?.GetAttribute("href");
        return !string.IsNullOrWhiteSpace(canonical) && Uri.TryCreate(final, canonical, out var main) && !Same(main, variant)
            ? Answer.MainAddress : Answer.Duplicate;
    }

    private static bool Same(Uri a, Uri b) => a.Authority == b.Authority && a.AbsolutePath == b.AbsolutePath;
}
