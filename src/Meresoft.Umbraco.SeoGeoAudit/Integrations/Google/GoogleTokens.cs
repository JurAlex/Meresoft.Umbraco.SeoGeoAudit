using System.Net;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Json;
using Microsoft.Extensions.Logging;

namespace Meresoft.Umbraco.SeoGeoAudit.Integrations.Google;

internal sealed record GoogleGrant(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt)
{
    internal bool Usable(string? rejected) => AccessToken != rejected && ExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1);
}

/// <summary>Exchanges authorization codes and refresh tokens, and repeats requests after temporary failures.</summary>
internal static class GoogleTokens
{
    internal static Dictionary<string, string> Code(string code, string verifier, string redirectUri) => new()
    {
        ["grant_type"] = "authorization_code", ["code"] = code,
        ["code_verifier"] = verifier, ["redirect_uri"] = redirectUri
    };

    internal static Dictionary<string, string> Refresh(GoogleGrant grant) => new()
    {
        ["grant_type"] = "refresh_token", ["refresh_token"] = grant.RefreshToken
    };

    internal static async Task<GoogleGrant> RequestAsync(HttpClient http, Dictionary<string, string> exchange,
        string clientId, string clientSecret, ILogger logger, CancellationToken ct)
    {
        exchange["client_id"] = clientId;
        exchange["client_secret"] = clientSecret;
        string body;
        try
        {
            using var response = await SendAsync(http, () => new HttpRequestMessage(HttpMethod.Post, "https://oauth2.googleapis.com/token")
            {
                Content = new FormUrlEncodedContent(exchange)
            }, logger, ct);
            body = await response.Content.ReadAsStringAsync(ct);
        }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.BadRequest)
        {
            // Google answers 400 when the consent was withdrawn or has expired. Only a new sign-in helps.
            throw new HttpRequestException("Google rejected the grant.", null, HttpStatusCode.Unauthorized);
        }
        TokenResponse? token;
        try
        {
            token = NewtonsoftJsonSerializer.Instance.Deserialize<TokenResponse>(body);
        }
        catch (Newtonsoft.Json.JsonException)
        {
            throw new HttpRequestException("Invalid OAuth response.");
        }
        // A refresh usually keeps the refresh token and does not repeat it.
        var refresh = token?.RefreshToken ?? exchange.GetValueOrDefault("refresh_token");
        if (string.IsNullOrEmpty(token?.AccessToken) || string.IsNullOrEmpty(refresh))
            throw new HttpRequestException("Incomplete OAuth grant.");
        return new GoogleGrant(token.AccessToken, refresh, DateTimeOffset.UtcNow.AddSeconds(token.ExpiresInSeconds ?? 3600));
    }

    internal static async Task<HttpResponseMessage> SendAsync(HttpClient http, Func<HttpRequestMessage> create, ILogger logger, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            using var request = create();
            var delay = TimeSpan.FromMilliseconds(500 * (1 << attempt));
            try
            {
                var response = await http.SendAsync(request, ct);
                if (response.IsSuccessStatusCode)
                    return response;
                using (response)
                {
                    if (attempt >= 3 || ((int)response.StatusCode < 500 &&
                        response.StatusCode is not (HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests)))
                        throw new HttpRequestException("Google request failed.", null, response.StatusCode);
                    var header = response.Headers.RetryAfter;
                    var retry = header?.Delta ?? (header?.Date - DateTimeOffset.UtcNow);
                    if (retry > TimeSpan.FromSeconds(30))
                        throw new HttpRequestException("Retry postponed.", null, response.StatusCode);
                    if (retry > delay) delay = retry.Value;
                }
            }
            catch (HttpRequestException ex) when (ex.StatusCode is null && attempt < 3) { }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested && attempt < 3) { }

            logger.LogWarning("Retrying Google request, attempt {Retry} of 3", attempt + 1);
            await Task.Delay(delay, ct);
        }
    }
}
