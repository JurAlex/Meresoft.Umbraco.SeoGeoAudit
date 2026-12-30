using System.Security.Claims;
using Meresoft.Umbraco.SeoGeoAudit.Backoffice;
using Microsoft.AspNetCore.Authorization;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Services;
using Umbraco.Extensions;

namespace Meresoft.Umbraco.SeoGeoAudit.Security;

internal sealed record AuditPermission(string Name) : IAuthorizationRequirement;

/// <summary>
/// Derives grants from the Umbraco user: the section allows reading, running and exporting, the start nodes limit
/// the sites and pages. They are added to the principal of the current request only.
/// </summary>
internal sealed class AuditPermissionHandler(IBackOfficeSecurityAccessor security, IEntityService entities, AppCaches caches)
    : AuthorizationHandler<AuditPermission>
{
    private const string Source = "SeoGeoAudit.Umbraco";

    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, AuditPermission requirement)
    {
        if (context.User.Identities.All(i => i.AuthenticationType != Source)) context.User.AddIdentity(Grants());
        if (context.User.IsInRole("admin") || context.User.HasClaim("permission", requirement.Name)) context.Succeed(requirement);
        return Task.CompletedTask;
    }

    private ClaimsIdentity Grants()
    {
        var identity = new ClaimsIdentity(Source);
        if (security.BackOfficeSecurity?.CurrentUser is not { } user ||
            !user.AllowedSections.Contains("SeoGeoAudit", StringComparer.OrdinalIgnoreCase)) return identity;
        foreach (var name in new[] { SeoGeoAuditPermissions.Read, SeoGeoAuditPermissions.Run, SeoGeoAuditPermissions.Export })
            identity.AddClaim(new Claim("permission", name));
        foreach (var node in user.CalculateContentStartNodeIds(entities, caches) ?? [])
            identity.AddClaim(node == Constants.System.Root ? new Claim(AuditAccess.AllSites, "true")
                : new Claim(AuditAccess.StartNode, node.ToString()));
        return identity;
    }
}
