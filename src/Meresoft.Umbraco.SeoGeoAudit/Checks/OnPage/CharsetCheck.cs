using System.Text;
using System.Text.RegularExpressions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;

/// <summary>Checks the first 1024 bytes for a character encoding declaration.</summary>
public sealed class CharsetCheck : AuditCheckBase
{
    public override string Id => "onpage.charset";
    public override string Title => "Early charset declaration";
    public override AuditCategory Category => AuditCategory.OnPage;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Seo;
    public override bool AutoFixable => false;
    public override string Description => "Checks the first 1024 bytes for a character encoding declaration";
    public override string Recommendation => "Place a charset meta tag at the start of the document head";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        using var response = await ctx.Http.GetAsync(ctx.Url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        var prefix = new byte[1024];
        var count = await stream.ReadAtLeastAsync(prefix, prefix.Length, throwOnEndOfStream: false, cancellationToken: ct);
        using var document = TechnicalHelpers.ParseHtml(Encoding.ASCII.GetString(prefix, 0, count));
        foreach (var meta in document.QuerySelectorAll("meta"))
        {
            if (!string.IsNullOrWhiteSpace(meta.GetAttribute("charset")))
                return CheckResult.Pass();

            if (string.Equals(meta.GetAttribute("http-equiv"), "content-type", StringComparison.OrdinalIgnoreCase) &&
                SafeRegex.IsMatch(meta.GetAttribute("content") ?? "", @"(?:^|;)\s*charset\s*=\s*\S+", RegexOptions.IgnoreCase))
                return CheckResult.Pass();
        }
        return CheckResult.Fail("Charset not declared in first 1024 bytes on {0}", ctx.Url);
    }
}
