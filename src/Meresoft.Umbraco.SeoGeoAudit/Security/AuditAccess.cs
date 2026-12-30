using System.Security.Claims;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.EntityFrameworkCore;
using Umbraco.Cms.Core.Models.PublishedContent;

namespace Meresoft.Umbraco.SeoGeoAudit.Security;

// Only trusted backoffice authentication may issue these grants. A site grant covers reading its complete reports.
internal static class AuditAccess
{
    internal static bool HasSite(this ClaimsPrincipal user, int? root) =>
        user.IsInRole("admin") || root is > 0 && user.HasClaim("SeoGeoAudit.Site", root.Value.ToString());

    internal static int Root(IPublishedContent page) =>
        page.Path.Split(',').Select(s => int.TryParse(s, out var id) ? id : 0).FirstOrDefault(id => id > 0);

    internal static bool CanAudit(this ClaimsPrincipal user, IPublishedContent page) =>
        user.IsInRole("admin") || user.HasSite(Root(page)) && user.HasClaim("SeoGeoAudit.Document", page.Id.ToString());

    internal static int[]? EditableDocuments(this ClaimsPrincipal user)
    {
        if (user.IsInRole("admin")) return null;
        return user.FindAll("SeoGeoAudit.Edit").Where(c => user.HasClaim("SeoGeoAudit.Document", c.Value))
            .Select(c => int.TryParse(c.Value, out var id) ? id : 0).Where(id => id > 0).Distinct().ToArray();
    }

    internal static bool CanEdit(this ClaimsPrincipal user, int id) =>
        user.IsInRole("admin") || user.HasClaim("SeoGeoAudit.Edit", id.ToString()) && user.HasClaim("SeoGeoAudit.Document", id.ToString());

    internal static IQueryable<AuditRun> VisibleRuns(this AuditDbContext db, ClaimsPrincipal user)
    {
        var query = db.AuditRuns.AsNoTracking();
        if (user.IsInRole("admin")) return query;
        var roots = user.FindAll("SeoGeoAudit.Site").Select(c => int.TryParse(c.Value, out var id) ? id : 0)
            .Where(id => id > 0).Distinct().ToArray();
        return query.Where(r => r.SiteId.HasValue && roots.Contains(r.SiteId.Value)
            && !db.Set<ResultScope>().Any(s => s.RunId == r.Id && (s.SiteId != r.SiteId || s.SourceRootId.HasValue && !roots.Contains(s.SourceRootId.Value))));
    }
}
