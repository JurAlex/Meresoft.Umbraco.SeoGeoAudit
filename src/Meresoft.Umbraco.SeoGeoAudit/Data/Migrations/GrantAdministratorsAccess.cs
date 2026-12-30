using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Infrastructure.Migrations;

namespace Meresoft.Umbraco.SeoGeoAudit.Data.Migrations;

/// <summary>
/// Opens the section to the Administrators group. Runs once, with a new installation, so access that an
/// administrator removes later stays removed.
/// </summary>
public sealed class GrantAdministratorsAccess(IMigrationContext ctx, IUserGroupService groups) : AsyncMigrationBase(ctx)
{
    protected override async Task MigrateAsync()
    {
        var administrators = await groups.GetAsync(Constants.Security.AdminGroupKey);
        if (administrators != null)
        {
            administrators.AddAllowedSection("SeoGeoAudit");
            if ((await groups.UpdateAsync(administrators, Constants.Security.SuperUserKey)).Success) return;
        }
        // Access can be granted by hand, so this is no reason to stop the site from starting.
        Logger.LogWarning("The SEO GEO Audit section was not opened to administrators. Add it under Users, User groups.");
    }
}
