// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Identity.Client;

namespace D365Tools.Connection.Tests.TestSupport;

/// <summary>A recorded HTTP request.</summary>
/// <param name="Method">The method.</param>
/// <param name="Uri">The URI.</param>
/// <param name="Body">The body as text.</param>
internal sealed record RecordedRequest(HttpMethod Method, Uri Uri, string Body);

/// <summary>
/// An offline stand-in for the Microsoft identity platform: MSAL talks to it through
/// <see cref="IMsalHttpClientFactory"/>, so the real MSAL request building runs without any network access.
/// Every request is recorded for parameter assertions.
/// </summary>
internal sealed class FakeIdentityServer : HttpMessageHandler, IMsalHttpClientFactory
{
    public const string TenantId = "11111111-1111-1111-1111-111111111111";
    public const string UserId = "22222222-2222-2222-2222-222222222222";
    public const string Username = "user@contoso.example";

    private static readonly int[] _errorCodes = [0];

    private readonly Lock _lock = new();
    private readonly List<RecordedRequest> _requests = [];

    /// <summary>Gets or sets the access token returned by the token endpoints.</summary>
    public string AccessToken { get; set; } = "fake-access-token";

    /// <summary>Gets or sets an OAuth error code; when set, the token endpoint fails with it.</summary>
    public string? TokenError { get; set; }

    /// <summary>Gets the recorded requests.</summary>
    public IReadOnlyList<RecordedRequest> Requests
    {
        get
        {
            lock (_lock)
            {
                return [.. _requests];
            }
        }
    }

    /// <summary>Gets the recorded token requests (POST to a token endpoint).</summary>
    public IReadOnlyList<RecordedRequest> TokenRequests =>
        [.. Requests.Where(request => request.Uri.AbsolutePath.EndsWith("/oauth2/v2.0/token", StringComparison.Ordinal))];

    public HttpClient GetHttpClient() => new(this, disposeHandler: false);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        lock (_lock)
        {
            _requests.Add(new RecordedRequest(request.Method, request.RequestUri!, body));
        }

        return Respond(request.RequestUri!, body);
    }

    private static HttpResponseMessage Json(object value, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json") };

    private static string Base64Url(string text) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(text)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string IdToken()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var header = Base64Url("""{"alg":"none","typ":"JWT"}""");
        var payload = Base64Url(JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["aud"] = "client",
            ["iss"] = $"https://login.microsoftonline.com/{TenantId}/v2.0",
            ["iat"] = now,
            ["nbf"] = now,
            ["exp"] = now + 3600,
            ["oid"] = UserId,
            ["sub"] = "subject",
            ["tid"] = TenantId,
            ["preferred_username"] = Username,
            ["ver"] = "2.0",
        }));
        return header + "." + payload + ".";
    }

    private HttpResponseMessage Respond(Uri uri, string body)
    {
        var path = uri.AbsolutePath;
        if (path.EndsWith("/oauth2/v2.0/token", StringComparison.Ordinal))
        {
            return TokenError is null ? Token(body.Contains("grant_type=client_credentials", StringComparison.Ordinal)) : Error(TokenError);
        }

        if (path.EndsWith("/oauth2/v2.0/devicecode", StringComparison.Ordinal))
        {
            return Json(new Dictionary<string, object>
            {
                ["user_code"] = "FAKE-CODE",
                ["device_code"] = "fake-device-code",
                ["verification_uri"] = "https://microsoft.com/devicelogin",
                ["expires_in"] = 900,
                ["interval"] = 1,
                ["message"] = "Enter the code.",
            });
        }

        if (path.Contains("/userrealm/", StringComparison.Ordinal))
        {
            return Json(new Dictionary<string, object>
            {
                ["ver"] = "1.0",
                ["account_type"] = "Managed",
                ["domain_name"] = "contoso.example",
                ["cloud_instance_name"] = "microsoftonline.com",
                ["cloud_audience_urn"] = "urn:federation:MicrosoftOnline",
            });
        }

        if (path.Contains("/metadata/identity/oauth2/token", StringComparison.Ordinal))
        {
            return TokenError is null
                ? Json(new Dictionary<string, object>
                {
                    ["access_token"] = AccessToken,
                    ["expires_on"] = (DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 3600).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["resource"] = "https://contoso.crm.dynamics.com",
                    ["token_type"] = "Bearer",
                    ["client_id"] = "mi-client",
                })
                : Error(TokenError);
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private HttpResponseMessage Token(bool appOnly)
    {
        var response = new Dictionary<string, object>
        {
            ["token_type"] = "Bearer",
            ["expires_in"] = 3600,
            ["ext_expires_in"] = 3600,
            ["access_token"] = AccessToken,
        };
        if (!appOnly)
        {
            response["scope"] = "https://contoso.crm.dynamics.com/.default";
            response["refresh_token"] = "fake-refresh-token";
            response["id_token"] = IdToken();
            response["client_info"] = Base64Url($$"""{"uid":"{{UserId}}","utid":"{{TenantId}}"}""");
        }

        return Json(response);
    }

    private static HttpResponseMessage Error(string code) =>
        Json(
            new Dictionary<string, object>
            {
                ["error"] = code,
                ["error_description"] = "AADSTS00000: fake failure.",
                ["error_codes"] = _errorCodes,
            },
            HttpStatusCode.BadRequest);
}
