using Meresoft.Umbraco.SeoGeoAudit.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;

namespace Meresoft.Umbraco.SeoGeoAudit.Backoffice.Controllers;

/// <summary>Rules shared by every plugin endpoint: backoffice access, no caching and a supported database.</summary>
[ApiController]
[Authorize(Policy = "BackOfficeAccess")]
[AuditEndpoint]
public abstract class AuditControllerBase : ControllerBase;

/// <summary>Marks a controller that also answers when the plugin is off.</summary>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class WorksWithoutDatabaseAttribute : Attribute;

// Runs after authorization and before the controller and its database context are created.
[AttributeUsage(AttributeTargets.Class)]
internal sealed class AuditEndpointAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        if (context.HttpContext.RequestServices.GetRequiredService<AuditDatabase>().Supported ||
            context.ActionDescriptor.EndpointMetadata.OfType<WorksWithoutDatabaseAttribute>().Any()) return;
        context.Result = new ObjectResult(new ProblemDetails
        {
            Status = 503, Title = "Unsupported database", Detail = AuditDatabase.UnsupportedReason
        }) { StatusCode = 503 };
    }

    public void OnResourceExecuted(ResourceExecutedContext context) { }
}
