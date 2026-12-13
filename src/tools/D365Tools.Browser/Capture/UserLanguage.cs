// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Browser.Routing;
using D365Tools.Connection.Dataverse;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Browser.Capture;

/// <summary>
/// Shows the Unified Interface in another language for one capture. The client has no URL parameter for the language,
/// so the user's interface language (<c>usersettings.uilanguageid</c>) is switched before the page opens and switched
/// back right after the screenshot, also when the capture fails. Captures run one at a time, so no other capture sees
/// the switched setting.
/// </summary>
internal sealed class UserLanguage : IAsyncDisposable
{
    private readonly EnvironmentClient _client;
    private readonly Uri _settings;
    private readonly int _original;

    private UserLanguage(EnvironmentClient client, Uri settings, int original)
    {
        _client = client;
        _settings = settings;
        _original = original;
    }

    /// <summary>Switches the language when it differs from the user's.</summary>
    /// <param name="client">The authenticated client.</param>
    /// <param name="environment">The environment URL.</param>
    /// <param name="language">The language (LCID).</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Restores the language when disposed; null when nothing was switched.</returns>
    /// <exception cref="D365Exception"><see cref="BrowserErrorKeys.LanguageNotProvisioned"/> or <see cref="BrowserErrorKeys.LanguageFailed"/>.</exception>
    public static async Task<UserLanguage?> SwitchAsync(EnvironmentClient client, Uri environment, int language, CancellationToken cancellationToken)
    {
        var api = WindowsServiceConnector.ApiRoot(environment);
        var provisioned = await GetAsync(client, new Uri(api, "RetrieveProvisionedLanguages()"), cancellationToken);
        if (!provisioned.GetProperty("RetrieveProvisionedLanguages").EnumerateArray().Any(item => item.GetInt32() == language))
        {
            throw new D365Exception(BrowserErrorKeys.LanguageNotProvisioned, new TranslationArgument("language", language));
        }

        var user = (await GetAsync(client, new Uri(api, "WhoAmI"), cancellationToken)).GetProperty("UserId").GetGuid();
        var settings = new Uri(api, "usersettingscollection(" + user.ToString() + ")");
        var current = (await GetAsync(client, new Uri(settings + "?$select=uilanguageid"), cancellationToken)).GetProperty("uilanguageid").GetInt32();
        if (current == language)
        {
            return null;
        }

        await PatchAsync(client, settings, language, cancellationToken);
        return new UserLanguage(client, settings, current);
    }

    /// <summary>Switches the language back.</summary>
    /// <returns>A task.</returns>
    public async ValueTask DisposeAsync() => await PatchAsync(_client, _settings, _original, CancellationToken.None);

    private static async Task<JsonElement> GetAsync(EnvironmentClient client, Uri uri, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Add("Accept", "application/json");
        using var response = await client.SendAsync(request, cancellationToken);
        Ensure(response);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return document.RootElement.Clone();
    }

    private static async Task PatchAsync(EnvironmentClient client, Uri settings, int language, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Patch, settings)
        {
            Content = new StringContent("{\"uilanguageid\":" + language + "}", Encoding.UTF8, "application/json"),
        };
        using var response = await client.SendAsync(request, cancellationToken);
        Ensure(response);
    }

    private static void Ensure(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new D365Exception(BrowserErrorKeys.LanguageFailed, new TranslationArgument("status", (int)response.StatusCode));
        }
    }
}
