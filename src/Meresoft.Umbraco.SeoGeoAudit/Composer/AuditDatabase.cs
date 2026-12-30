using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.Extensions.Configuration;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Configuration.Models;

namespace Meresoft.Umbraco.SeoGeoAudit.Composer;

/// <summary>Both composers must agree before registering any part of the plugin.</summary>
internal static class AuditDatabase
{
    internal static bool Supported(IConfiguration configuration)
    {
        const string key = "umbracoDbDSN";
        var provider = configuration.GetConnectionString(key + ConnectionStrings.ProviderNamePostfix)
            ?? ConnectionStrings.DefaultProviderName;
        return !string.IsNullOrWhiteSpace(configuration.GetConnectionString(key)) &&
            string.Equals(provider, Constants.ProviderNames.SQLServer, StringComparison.OrdinalIgnoreCase);
    }

    // MVC can discover controllers through the host even when the plugin has not registered them.
    internal sealed class HideControllers : IApplicationModelConvention
    {
        public void Apply(ApplicationModel model)
        {
            for (var i = model.Controllers.Count - 1; i >= 0; i--)
                if (model.Controllers[i].ControllerType.Assembly == typeof(AuditDatabase).Assembly)
                    model.Controllers.RemoveAt(i);
        }
    }
}
