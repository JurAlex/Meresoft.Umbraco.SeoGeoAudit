using System.Net;
using Meresoft.Umbraco.SeoGeoAudit.Abstractions;
using Meresoft.Umbraco.SeoGeoAudit.Engine;

namespace Meresoft.Umbraco.SeoGeoAudit.Checks.Technical;

/// <summary>Checks that the site opens at one of the addresses with and without www.</summary>
public sealed class HostVariantCheck : AuditCheckBase
{
    public override string Id => "tech.host.www";
    public override string Title => "Address with and without www";
    public override AuditCategory Category => AuditCategory.Technical;
    public override AuditSeverity Severity => AuditSeverity.Recommendation;
    public override AuditApplicability AppliesTo => AuditApplicability.Seo;
    public override string Description => "Checks that only one of the hosts with and without www shows the site";
    public override string Recommendation => "Redirect the second host to the main one with HTTP 301";

    protected override async Task<CheckResult> ExecuteCoreAsync(AuditContext ctx, CancellationToken ct)
    {
        var site = new Uri(ctx.SiteDomain);
        if (!site.IsDefaultPort || site.IsLoopback || !site.IdnHost.Contains('.') || IPAddress.TryParse(site.IdnHost, out _))
            return CheckResult.NotApplicable("The address has no variant with www");
        var host = site.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? site.Host[4..] : "www." + site.Host;
        try
        {
            return await AddressVariants.ReadAsync(ctx, new Uri($"{site.Scheme}://{host}/"), ct) switch
            {
                AddressVariants.Answer.MainAddress => CheckResult.Pass(),
                AddressVariants.Answer.Duplicate => CheckResult.Fail("{0} shows a page instead of redirecting to {1}", host, site.Host),
                _ => CheckResult.NotApplicable($"{host} does not show a page")
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return CheckResult.NotApplicable($"{host} does not answer");
        }
    }
}
