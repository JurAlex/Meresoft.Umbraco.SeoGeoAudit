using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice.Models;
using Meresoft.Umbraco.SeoGeoAudit.Engine;
using Microsoft.EntityFrameworkCore;

namespace Meresoft.Umbraco.SeoGeoAudit.Data;

/// <summary>Groups the findings of a run by check and traces them to document types and templates.</summary>
internal static class ProblemReport
{
    private const int MaxPlaces = 20;

    internal static async Task<PageResponse<FindingGroup>> GroupsAsync(AuditDbContext db,
        IQueryable<AuditRunCheckResult> results, string mode, int page, int pageSize, Func<int, Task<string?>> template,
        CancellationToken ct)
    {
        var groups = from r in results
                     join s in db.Set<ResultScope>() on r.Id equals s.ResultId into scopes
                     from s in scopes.DefaultIfEmpty()
                     group r by new
                     {
                         Url = mode == "page" ? r.PageUrl : null,
                         DocumentType = mode == "documentType" ? s!.DocumentType : null,
                         TemplateId = mode == "template" ? s!.TemplateId : null
                     } into g
                     select new
                     {
                         g.Key.Url, g.Key.DocumentType, g.Key.TemplateId, Occurrences = g.Count(),
                         Pages = g.Where(r => r.DocumentId != null && r.PageUrl != null).Select(r => r.PageUrl).Distinct().Count()
                     };
        var total = await groups.CountAsync(ct);
        var rows = await groups.OrderByDescending(g => g.Occurrences).ThenBy(g => g.Url)
            .ThenBy(g => g.DocumentType).ThenBy(g => g.TemplateId)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var items = new List<FindingGroup>();
        foreach (var row in rows)
            items.Add(new FindingGroup(row.Url, row.DocumentType, row.TemplateId,
                row.TemplateId is int id ? await template(id) ?? $"Template #{id}" : null, row.Pages, row.Occurrences));
        return new(items, total, page, pageSize);
    }

    internal static async Task<List<ProblemDto>> LoadAsync(AuditDbContext db, IQueryable<AuditRunCheckResult> results,
        AuditSeverity? severity, Func<int, Task<string?>> template, CancellationToken ct)
    {
        // The database counts the rows. The number of groups depends on checks and templates, not on pages.
        var groups = await (from r in results
                            where r.Status == AuditStatus.Failed || r.Status == AuditStatus.Error || r.Status == AuditStatus.Passed
                            join s in db.Set<ResultScope>() on r.Id equals s.ResultId into scopes
                            from s in scopes.DefaultIfEmpty()
                            group r by new { r.CheckId, r.Category, r.Severity, r.Status, s!.DocumentType, s.TemplateId } into g
                            select new { g.Key.CheckId, g.Key.Category, g.Key.Severity, g.Key.Status, g.Key.DocumentType, g.Key.TemplateId, Count = g.Count() })
            .ToListAsync(ct);
        var names = new Dictionary<int, string>();
        var problems = new List<(AuditSeverity Severity, ProblemDto Problem)>();
        foreach (var check in groups.GroupBy(g => g.CheckId))
        foreach (var problem in check.Where(g => g.Status != AuditStatus.Passed && (severity == null || g.Severity == severity))
                     .GroupBy(g => new { g.Category, g.Severity, g.Status }))
        {
            var status = problem.Key.Status;
            // A page whose check failed to run was not checked, unless that failure is the problem itself.
            var places = problem.Where(g => g.DocumentType != null).Select(g => (g.DocumentType, g.TemplateId, Affected: g.Count,
                    Checked: check.Where(c => c.DocumentType == g.DocumentType && c.TemplateId == g.TemplateId &&
                        (c.Status != AuditStatus.Error || c.Status == status)).Sum(c => c.Count)))
                .OrderByDescending(p => p.Affected).ThenBy(p => p.DocumentType, StringComparer.Ordinal).ThenBy(p => p.TemplateId).ToArray();
            var listed = new List<ProblemPlace>();
            foreach (var place in places.Take(MaxPlaces))
            {
                string? name = null;
                if (place.TemplateId is int id && !names.TryGetValue(id, out name))
                    names[id] = name = await template(id) ?? $"Template #{id}";
                listed.Add(new ProblemPlace(place.DocumentType!, place.TemplateId ?? 0, name, place.Affected, place.Checked));
            }
            problems.Add((problem.Key.Severity, new ProblemDto(check.Key, problem.Key.Category.ToString(), problem.Key.Severity.ToString(),
                status.ToString(), FindingClassification.Priority(status, problem.Key.Severity), CheckScopes.Diagnostic(check.Key),
                CheckScopes.Name(check.Key), problem.Sum(g => g.Count),
                Cause(places.Select(p => (p.Affected, p.Checked)).ToArray()), places.Length, listed)));
        }
        return [.. problems.OrderBy(p => p.Problem.Status == nameof(AuditStatus.Error)).ThenBy(p => p.Severity)
            .ThenByDescending(p => p.Problem.Count).ThenBy(p => p.Problem.CheckId, StringComparer.Ordinal).Select(p => p.Problem)];
    }

    /// <summary>
    /// A template is to blame when nearly all of its pages are affected and there are enough of them to tell.
    /// Two such templates, with no partly affected ones, point to the layout they share.
    /// </summary>
    internal static string? Cause((int Affected, int Checked)[] places)
    {
        if (places.Length == 0) return null;
        static bool Whole((int Affected, int Checked) place) => place.Affected * 10L >= place.Checked * 9L;
        var templates = places.Count(p => p.Affected >= 3 && Whole(p));
        return templates == 0 ? "Pages" : templates > 1 && places.All(Whole) ? "Layout" : "Template";
    }
}
