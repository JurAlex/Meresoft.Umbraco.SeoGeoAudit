using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.DependencyInjection;

namespace Meresoft.Umbraco.SeoGeoAudit.Security;

internal static class OutboundHttp
{
    internal const int MaxBytes = 8 * 1024 * 1024;
    private static readonly System.Net.IPNetwork[] Restricted = new[]
    {
        "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16",
        "172.16.0.0/12", "192.0.0.0/24", "192.0.2.0/24", "192.88.99.0/24", "192.168.0.0/16",
        "198.18.0.0/15", "198.51.100.0/24", "203.0.113.0/24", "224.0.0.0/3", "168.63.129.16/32",
        "2001::/23", "2001:db8::/32", "2002::/16", "3fff::/20"
    }.Select(System.Net.IPNetwork.Parse).ToArray();

    internal static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (address.AddressFamily == AddressFamily.InterNetworkV6 &&
            (address.ScopeId != 0 || (address.GetAddressBytes()[0] & 0xe0) != 0x20)) return false;
        return !Restricted.Any(network => network.Contains(address));
    }

    internal static IHttpClientBuilder SecureTransport(this IHttpClientBuilder builder) =>
        builder.RemoveAllLoggers().ConfigureHttpClient(client => client.MaxResponseContentBufferSize = MaxBytes)
            .ConfigurePrimaryHttpMessageHandler(() => new Guard(new SocketsHttpHandler
            {
                UseCookies = false, AllowAutoRedirect = false, UseProxy = false,
                ConnectCallback = ConnectAsync, PooledConnectionLifetime = TimeSpan.FromMinutes(2)
            }));

    internal sealed class Guard(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri is not { IsDefaultPort: true, UserInfo.Length: 0, Scheme: "https" or "http" } uri
                || uri.IsLoopback || request.Headers.Host != null || request.Version.Major > 2
                || request.VersionPolicy == HttpVersionPolicy.RequestVersionOrHigher
                || IPAddress.TryParse(uri.IdnHost, out var ip) && !IsPublic(ip))
                throw new HttpRequestException("Outbound address denied.");
            return base.SendAsync(request, ct);
        }
    }

    private static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken ct)
    {
        var endpoint = context.DnsEndPoint;
        var addresses = await Dns.GetHostAddressesAsync(endpoint.Host, ct);
        if (addresses.Length == 0 || !addresses.All(IsPublic))
            throw new HttpRequestException("Outbound address denied.");

        // Use the validated addresses directly, avoiding a second DNS lookup.
        foreach (var address in addresses)
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, endpoint.Port), ct);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (SocketException) { socket.Dispose(); }
            catch { socket.Dispose(); throw; }
        }
        throw new HttpRequestException("Outbound connection failed.");
    }
}
