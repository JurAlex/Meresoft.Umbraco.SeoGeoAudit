using System.Security.Claims;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.EntityFrameworkCore;
using Umbraco.Cms.Core.Models.PublishedContent;

namespace Meresoft.Umbraco.SeoGeoAudit.Security;

// Only trusted backoffice authentication may issue these grants. A site grant covers reading its complete reports.
internal static class AuditAccess
{
    private const string Site = "SeoGeoAudit.Site";
    internal const string AllSites = "SeoGeoAudit.AllSites";
    internal const string StartNode = "SeoGeoAudit.StartNode";

    internal static bool HasAllSites(this ClaimsPrincipal user) => user.IsInRole("admin") || user.HasClaim(AllSites, "true");

    internal static bool HasSite(this ClaimsPrincipal user, int? root) =>
        user.HasAllSites() || root is > 0 && Sites(user).Contains(root.Value);

    /// <summary>
    /// Provider credentials and data. The host grants them per site, so the section and its start nodes do not count.
    /// </summary>
    internal static bool HasIntegrationSite(this ClaimsPrincipal user, int root) =>
        user.IsInRole("admin") || root > 0 && user.HasClaim(Site, root.ToString());

    // A start node counts as a site only when it is the site's root. Deeper ones are never equal to a root ID.
    private static int[] Sites(ClaimsPrincipal user, bool startNodes = true) =>
        user.FindAll(c => c.Type == Site || startNodes && c.Type == StartNode)
            .Select(c => int.TryParse(c.Value, out var id) ? id : 0).Where(id => id > 0).Distinct().ToArray();

    private static bool InStartNode(ClaimsPrincipal user, IPublishedContent page) =>
        page.Path.Split(',').Any(id => user.HasClaim(StartNode, id));

    internal static int Root(IPublishedContent page) =>
        page.Path.Split(',').Select(s => int.TryParse(s, out var id) ? id : 0).FirstOrDefault(id => id > 0);

    internal static bool CanAudit(this ClaimsPrincipal user, IPublishedContent page) =>
        user.HasAllSites() || InStartNode(user, page) || user.HasSite(Root(page)) && user.HasClaim("SeoGeoAudit.Document", page.Id.ToString());

    internal static int[]? EditableDocuments(this ClaimsPrincipal user)
    {
        if (user.IsInRole("admin")) return null;
        return user.FindAll("SeoGeoAudit.Edit").Where(c => user.HasClaim("SeoGeoAudit.Document", c.Value))
            .Select(c => int.TryParse(c.Value, out var id) ? id : 0).Where(id => id > 0).Distinct().ToArray();
    }

    internal static bool CanEdit(this ClaimsPrincipal user, int id) =>
        user.IsInRole("admin") || user.HasClaim("SeoGeoAudit.Edit", id.ToString()) && user.HasClaim("SeoGeoAudit.Document", id.ToString());

    internal static IQueryable<AuditRun> VisibleRuns(this AuditDbContext db, ClaimsPrincipal user) =>
        user.HasAllSites() ? db.AuditRuns.AsNoTracking() : OfRoots(db, Sites(user));

    /// <summary>Runs whose provider data the user may read. Every root of a shared report needs the host's grant.</summary>
    internal static IQueryable<AuditRun> IntegrationRuns(this AuditDbContext db, ClaimsPrincipal user) =>
        user.IsInRole("admin") ? db.AuditRuns.AsNoTracking() : OfRoots(db, Sites(user, startNodes: false));

    private static IQueryable<AuditRun> OfRoots(AuditDbContext db, int[] roots) =>
        db.AuditRuns.AsNoTracking().Where(r => r.SiteId.HasValue && roots.Contains(r.SiteId.Value)
            && !db.Set<ResultScope>().Any(s => s.RunId == r.Id && (s.SiteId != r.SiteId || s.SourceRootId.HasValue && !roots.Contains(s.SourceRootId.Value))));

    /// <summary>Runs whose results for this page the user may read, once <see cref="CanAudit"/> allows the page.</summary>
    internal static IQueryable<AuditRun> VisibleRuns(this AuditDbContext db, ClaimsPrincipal user, IPublishedContent page) =>
        InStartNode(user, page) ? db.AuditRuns.AsNoTracking() : db.VisibleRuns(user);
}
