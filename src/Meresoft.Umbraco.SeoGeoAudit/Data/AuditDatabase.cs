using Microsoft.Extensions.Configuration;
using Umbraco.Extensions;

namespace Meresoft.Umbraco.SeoGeoAudit.Data;

/// <summary>Tells whether the plugin can work with the database of the site.</summary>
/// <remarks>Reads the configuration on every call: the Umbraco installer can choose the database after startup.</remarks>
public sealed class AuditDatabase(IConfiguration config)
{
    internal const string UnsupportedReason =
        "SEO GEO Audit is off because it requires SQL Server and this site uses another database. The site itself is not affected.";

    /// <summary>Connection string of the site, or null before the site is installed.</summary>
    public string? ConnectionString => config.GetUmbracoConnectionString();

    /// <summary>False when the site uses a database other than SQL Server.</summary>
    public bool Supported
    {
        get
        {
            config.GetUmbracoConnectionString(out var provider);
            return string.IsNullOrEmpty(provider) || provider.EndsWith(".SqlClient", StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>The audit tables exist. Background work waits for this.</summary>
    internal volatile bool Ready;
}
