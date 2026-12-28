using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.Services;
using Umbraco.Extensions;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Umbraco;

/// <summary>Detects variant nodes published in only some cultures.</summary>
public sealed class PublishedStateConsistencyCheck : AuditCheckBase
{
    public override string Id => "umbraco.published-state.consistency";
    public override string Title => "Publication across cultures";
    public override AuditCategory Category => AuditCategory.Umbraco;
    public override AuditSeverity Severity => AuditSeverity.Warning;
    public override AuditApplicability AppliesTo => AuditApplicability.Both;
    public override bool AutoFixable => false;
    public override string Description => "Detects variant nodes published in only some cultures";
    public override string Recommendation => "Publish the missing language variants";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var languages = await ctx.Services.GetRequiredService<ILanguageService>().GetAllAsync();
        var cultures = languages.Select(l => l.IsoCode).ToArray();
        await foreach (var node in UmbracoHelpers.ContentAsync(ctx.Services, ct))
        {
            if (!node.ContentType.VariesByCulture())
                continue;

            var published = node.PublishedCultures.ToArray();
            if (published.Length == 0)
                continue;

            var missing = cultures.Except(published, StringComparer.OrdinalIgnoreCase).ToArray();
            if (missing.Length > 0)
                return CheckResult.Fail("Node {0} published in {1} but not in {2}", node.Id, string.Join(", ", published), string.Join(", ", missing));
        }
        return CheckResult.Pass();
    }
}
