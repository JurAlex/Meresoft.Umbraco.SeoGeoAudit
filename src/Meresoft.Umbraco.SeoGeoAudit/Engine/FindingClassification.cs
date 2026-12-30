using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Checks.OnPage;
using Meresoft.Umbraco.SeoGeoAudit.Configuration;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Meresoft.Umbraco.SeoGeoAudit.Engine;

internal static class FindingClassification
{
    internal static string? Priority(AuditStatus status, AuditSeverity severity) =>
        status != AuditStatus.Failed ? null : severity switch
        {
            AuditSeverity.Critical => "P1",
            AuditSeverity.Warning => "P2",
            AuditSeverity.Info => "P3",
            AuditSeverity.Recommendation => "R",
            _ => null
        };

    private enum Field { Developer, Title, Description, Alt, Links, Headings, Text, Author, PublishedDate, UpdatedDate, OpenGraph, Contacts, Schema }

    // Only confirmed, actionable metadata bindings qualify for editorial work.
    private static readonly Dictionary<string, Field> Rules = new(StringComparer.Ordinal)
    {
        ["content.author.present"] = Field.Author,
        ["content.author.schema"] = Field.Author,
        ["content.chunkability"] = Field.Text,
        ["content.citations"] = Field.Text,
        ["content.duplicate"] = Field.Text,
        ["content.faq.block"] = Field.Text,
        ["content.freshness"] = Field.UpdatedDate,
        ["content.front-loading"] = Field.Text,
        ["content.nap-consistency"] = Field.Contacts,
        ["content.published-date"] = Field.PublishedDate,
        ["content.question-headings"] = Field.Headings,
        ["content.thin"] = Field.Text,
        ["content.updated-date"] = Field.UpdatedDate,
        ["geo.ai-crawlers.allowed"] = Field.Developer,
        ["geo.ai-visibility.gsc"] = Field.Developer,
        ["geo.entity.linking"] = Field.Developer,
        ["geo.llms-txt.exists"] = Field.Developer,
        ["geo.llms-txt.valid"] = Field.Developer,
        ["geo.nap.gbp"] = Field.Contacts,
        ["geo.quotes.data-backed"] = Field.Developer,
        ["geo.structured-summary"] = Field.Developer,
        ["geo.topic-depth"] = Field.Developer,
        ["onpage.breadcrumbs"] = Field.Developer,
        ["onpage.charset"] = Field.Developer,
        ["onpage.description.exists"] = Field.Description,
        ["onpage.description.length"] = Field.Description,
        ["onpage.description.unique"] = Field.Description,
        ["onpage.h1.exists"] = Field.Headings,
        ["onpage.h1.unique"] = Field.Headings,
        ["onpage.headings.empty"] = Field.Headings,
        ["onpage.headings.hierarchy"] = Field.Headings,
        ["onpage.images.alt-empty"] = Field.Alt,
        ["onpage.images.alt-missing"] = Field.Alt,
        ["onpage.lang.attribute"] = Field.Developer,
        ["onpage.links.anchors"] = Field.Links,
        ["onpage.links.broken-internal"] = Field.Links,
        ["onpage.links.internal-count"] = Field.Links,
        ["onpage.links.nofollow-internal"] = Field.Links,
        ["onpage.og.tags"] = Field.OpenGraph,
        ["onpage.title.exists"] = Field.Title,
        ["onpage.title.keyword-position"] = Field.Developer,
        ["onpage.title.length"] = Field.Title,
        ["onpage.title.unique"] = Field.Title,
        ["onpage.twitter.tags"] = Field.Developer,
        ["onpage.viewport"] = Field.Developer,
        ["perf.cls"] = Field.Developer,
        ["perf.css.blocking"] = Field.Developer,
        ["perf.dom-size"] = Field.Developer,
        ["perf.fcp"] = Field.Developer,
        ["perf.images.dimensions"] = Field.Developer,
        ["perf.images.lazy"] = Field.Developer,
        ["perf.images.oversized"] = Field.Developer,
        ["perf.inp"] = Field.Developer,
        ["perf.js.blocking"] = Field.Developer,
        ["perf.lcp"] = Field.Developer,
        ["perf.no-js.content-accessible"] = Field.Developer,
        ["perf.ttfb"] = Field.Developer,
        ["schema.article"] = Field.Schema,
        ["schema.breadcrumblist"] = Field.Developer,
        ["schema.faqpage"] = Field.Schema,
        ["schema.generation.from-properties"] = Field.Schema,
        ["schema.jsonld.format"] = Field.Developer,
        ["schema.localbusiness"] = Field.Schema,
        ["schema.organization"] = Field.Developer,
        ["schema.product"] = Field.Schema,
        ["schema.review"] = Field.Schema,
        ["schema.sameas"] = Field.Schema,
        ["schema.validation.empty-fields"] = Field.Schema,
        ["schema.validation.required-fields"] = Field.Schema,
        ["schema.website"] = Field.Developer,
        ["tech.canonical.conflict"] = Field.Developer,
        ["tech.canonical.self"] = Field.Developer,
        ["tech.canonical.target"] = Field.Developer,
        ["tech.domains.multisite"] = Field.Developer,
        ["tech.hreflang.present"] = Field.Developer,
        ["tech.hreflang.reciprocal"] = Field.Developer,
        ["tech.http.page-status"] = Field.Developer,
        ["tech.http.redirect-chain"] = Field.Developer,
        ["tech.http.status-4xx"] = Field.Developer,
        ["tech.http.status-5xx"] = Field.Developer,
        ["tech.https.final"] = Field.Developer,
        ["tech.https.mixed-content"] = Field.Developer,
        ["tech.meta-robots.follow"] = Field.Developer,
        ["tech.meta-robots.noindex"] = Field.Developer,
        ["tech.robots.exists"] = Field.Developer,
        ["tech.robots.sitemap-link"] = Field.Developer,
        ["tech.robots.valid"] = Field.Developer,
        ["tech.sitemap.consistency"] = Field.Developer,
        ["tech.sitemap.exists"] = Field.Developer,
        ["tech.sitemap.index-bloat"] = Field.Developer,
        ["tech.sitemap.valid"] = Field.Developer,
        ["umbraco.content.seo-fields-empty"] = Field.Developer,
        ["umbraco.cultures.domains-map"] = Field.Developer,
        ["umbraco.doctype.no-template"] = Field.Developer,
        ["umbraco.exclude-paths.applied"] = Field.Developer,
        ["umbraco.media.alt-missing"] = Field.Developer,
        ["umbraco.media.unused"] = Field.Developer,
        ["umbraco.published-state.consistency"] = Field.Developer,
        ["umbraco.templates.master-seo-blocks"] = Field.Developer,
    };

    internal static IEnumerable<string> KnownChecks => Rules.Keys;
    internal static readonly string[] EditorChecks = Rules.Where(x => x.Value != Field.Developer).Select(x => x.Key).ToArray();

    internal static string? Target(AuditRunCheckResult row, string? field) =>
        row.Status != AuditStatus.Failed ? null :
        row.DocumentId != null && !string.IsNullOrWhiteSpace(field) && Rules.GetValueOrDefault(row.CheckId) != Field.Developer
            ? "Umbraco" : "Developer";

    /// <summary>Findings, other than recommendations, that an editor (or a developer) has to fix. The SQL form of <see cref="Target"/>.</summary>
    internal static IQueryable<AuditRunCheckResult> Fixes(this IQueryable<AuditRunCheckResult> rows, AuditDbContext db, Guid runId, bool inUmbraco, int[]? editable = null)
    {
        var scopes = db.Set<ResultScope>();
        return rows.Where(r => r.Status == AuditStatus.Failed && r.Severity != AuditSeverity.Recommendation &&
            (r.DocumentId != null && (editable == null || editable.Contains(r.DocumentId.Value)) && EditorChecks.Contains(r.CheckId) &&
             scopes.Any(s => s.RunId == runId && s.ResultId == r.Id && !string.IsNullOrWhiteSpace(s.EditorField))) == inUmbraco);
    }

    // Never promise a backoffice fix based on a check ID or the presence of a field alone.
    internal static async Task<string?> EditorFieldAsync(AuditContext ctx, string id, CancellationToken ct)
    {
        if (ctx.Page is not { } page) return null;
        var rule = Rules.GetValueOrDefault(id);
        if (rule == Field.Developer) return null;
        var title = rule == Field.Title;
        try
        {
            var fields = (ctx.Services.GetService<IOptions<PropertyMappingOptions>>()?.Value ?? new PropertyMappingOptions())
                .Resolve(page.ContentType.Alias, ctx.Culture);
            var aliases = rule switch
            {
                Field.Alt => fields.Alt,
                Field.Links => fields.Links,
                Field.Headings => fields.Headings,
                Field.Text => fields.Text,
                Field.Author => fields.Author,
                Field.PublishedDate => fields.PublishedDate,
                Field.UpdatedDate => fields.UpdatedDate,
                Field.OpenGraph => fields.OpenGraph,
                Field.Contacts => fields.Contacts,
                Field.Schema => fields.Schema,
                _ => title ? fields.Title : fields.Description
            };
            foreach (var alias in aliases)
            {
                if (string.IsNullOrWhiteSpace(alias) || alias.Length > 255 || page.GetProperty(alias) is not { } field) continue;
                ct.ThrowIfCancellationRequested();
                if (rule is not (Field.Title or Field.Description))
                {
                    if (PropertyAliases.Compatible(rule.ToString(), field.PropertyType.EditorAlias)) return alias;
                    continue;
                }
                var value = field.GetValue(ctx.Culture) as string;
                // Empty values and template fallbacks need an explicit site-owner mapping.
                var key = $"Meresoft:SeoGeoAudit:RenderedFields:{page.ContentType.Alias}:{alias}";
                if (ctx.Services.GetService<IConfiguration>()?.GetValue<bool>(key) == true &&
                    (string.IsNullOrWhiteSpace(value) || !id.EndsWith(".exists", StringComparison.Ordinal))) return alias;
                if (string.IsNullOrWhiteSpace(value)) continue;
                using var html = await OnPageHelpers.LoadAsync(ctx, ct);
                var rendered = title ? OnPageHelpers.GetTitle(html) : OnPageHelpers.GetMetaDescription(html);
                if (value.Trim() == rendered) return alias;
            }
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // Optional routing evidence must never change the outcome of a completed check.
        }
        return null;
    }
}
