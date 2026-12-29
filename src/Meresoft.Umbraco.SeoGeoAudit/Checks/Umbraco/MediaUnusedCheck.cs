using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using System.Text.RegularExpressions;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Umbraco;

/// <summary>Measures the proportion of media files absent from content properties.</summary>
public sealed class MediaUnusedCheck : AuditCheckBase
{
    public override string Id => "umbraco.media.unused";
    public override string Title => "Unused media";
    public override AuditCategory Category => AuditCategory.Umbraco;
    public override AuditSeverity Severity => AuditSeverity.Recommendation;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Measures the proportion of media files absent from content properties";
    public override string Recommendation => "Review unreferenced media before removing files";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var media = await UmbracoHelpers.GetAllMediaAsync(ctx.Services, ct);
        if (media.Count == 0)
            return CheckResult.Pass();

        var keys = new HashSet<Guid>();
        var ids = new HashSet<int>();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await foreach (var node in UmbracoHelpers.ContentAsync(ctx.Services, ct))
        {
            foreach (var value in node.Properties.SelectMany(p => p.Values))
            {
                Collect(value.EditedValue);
                if (!Equals(value.EditedValue, value.PublishedValue))
                    Collect(value.PublishedValue);
            }
        }

        var unused = media.Count(item => !keys.Contains(item.Key) && !ids.Contains(item.Id) &&
            !FilePaths(item.GetValue("umbracoFile")?.ToString() ?? "").Any(paths.Contains));
        var ratio = (decimal)unused / media.Count;
        return ratio > 0.20m ? CheckResult.Fail("{0} unused media files ({1:P0} of total)", unused, ratio) : CheckResult.Pass();

        void Collect(object? value)
        {
            if (string.IsNullOrWhiteSpace(value?.ToString()))
                return;

            var text = value.ToString()!;
            foreach (Match match in SafeRegex.Matches(text, @"(?i)\b[0-9a-f]{8}(?:-?[0-9a-f]{4}){3}-?[0-9a-f]{12}\b"))
                if (Guid.TryParse(match.Value, out var key))
                    keys.Add(key);

            foreach (var part in text.Trim('[', ']').Split(','))
                if (int.TryParse(part.Trim(' ', '"'), out var id))
                    ids.Add(id);

            paths.UnionWith(FilePaths(text));
        }

        static IEnumerable<string> FilePaths(string text) =>
            SafeRegex.Matches(text, @"/media/[^""'?#\s<>]+", RegexOptions.IgnoreCase).Select(m => m.Value);
    }
}
