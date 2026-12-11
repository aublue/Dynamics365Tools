// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace D365Tools.Connection.WebApi;

/// <summary>
/// Sends Web API operations and turns failures into faults (<see cref="WebApiFaults"/>). A <c>GET</c> whose URL is
/// longer than <see cref="MaxUrlLength"/> (a long FetchXML query) is sent inside a <c>$batch</c> request, which has
/// no URL length limit.
/// </summary>
internal sealed class WebApiTransport : IDisposable
{
    /// <summary>The longest URL sent directly; IIS rejects long query strings by default.</summary>
    public const int MaxUrlLength = 2048;

    /// <summary>Asks for all annotations: formatted values, lookup targets and FetchXML paging cookies.</summary>
    public const string PreferAnnotations = "odata.include-annotations=\"*\"";

    private readonly HttpClient _client;
    private readonly Func<string> _batchIds;

    /// <summary>Creates the transport.</summary>
    /// <param name="client">The authenticated HTTP client; the transport owns and disposes it.</param>
    /// <param name="apiRoot">The API root, for example <c>http://server/org/api/data/v9.1/</c>.</param>
    /// <param name="batchIds">Creates unique batch boundaries.</param>
    public WebApiTransport(HttpClient client, Uri apiRoot, Func<string>? batchIds = null)
    {
        _client = client;
        ApiRoot = apiRoot;
        _batchIds = batchIds ?? (() => Guid.NewGuid().ToString("N"));
        _client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        _client.DefaultRequestHeaders.Add("OData-MaxVersion", "4.0");
        _client.DefaultRequestHeaders.Add("OData-Version", "4.0");
    }

    /// <summary>Gets the API root.</summary>
    public Uri ApiRoot { get; }

    /// <summary>Gets the request timeout.</summary>
    internal TimeSpan Timeout => _client.Timeout;

    /// <summary>Sends one operation.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The answer.</returns>
    public async Task<WebApiResult> SendAsync(WebApiOperation operation, CancellationToken cancellationToken)
    {
        var url = new Uri(ApiRoot, operation.Path);
        if (operation.Method == HttpMethod.Get && url.AbsoluteUri.Length > MaxUrlLength)
        {
            return (await SendBatchAsync([operation], atomic: false, cancellationToken))[0];
        }

        using var request = new HttpRequestMessage(operation.Method, url);
        request.Headers.Add("Prefer", PreferAnnotations);
        if (operation.IfMatch is { } ifMatch)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        foreach (var (name, value) in operation.Headers)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        if (operation.Body is { } body)
        {
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        using var response = await _client.SendAsync(request, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        return response.IsSuccessStatusCode
            ? new WebApiResult(ParseBody(text), WebApiResult.ParseEntityId(response.Headers.NonValidated.TryGetValues("OData-EntityId", out var values) ? values.ToString() : null))
            : throw WebApiFaults.Create(response.StatusCode, text, ApiRoot.Host);
    }

    /// <summary>Sends operations in one <c>$batch</c> request.</summary>
    /// <param name="operations">The operations.</param>
    /// <param name="atomic">Whether they run in one transaction (one change set).</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The answers, in order.</returns>
    public async Task<IReadOnlyList<WebApiResult>> SendBatchAsync(IReadOnlyList<WebApiOperation> operations, bool atomic, CancellationToken cancellationToken)
    {
        var (body, boundary) = WebApiBatch.Write(operations, ApiRoot, atomic, _batchIds());
        var content = new StringContent(body, Encoding.UTF8);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse("multipart/mixed; boundary=" + boundary);
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(ApiRoot, "$batch")) { Content = content };
        using var response = await _client.SendAsync(request, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);

        // A failed change set answers with the status and the error of the failed operation, inside the multipart body.
        var parts = WebApiBatch.Read(text);
        var failed = parts.FirstOrDefault(part => !part.Succeeded);
        if (failed is not null)
        {
            throw WebApiFaults.Create(failed.Status, failed.Body, ApiRoot.Host);
        }

        return response.IsSuccessStatusCode
            ? [.. parts.Select(part => new WebApiResult(ParseBody(part.Body), WebApiResult.ParseEntityId(part.EntityId)))]
            : throw WebApiFaults.Create(response.StatusCode, text, ApiRoot.Host);
    }

    /// <inheritdoc/>
    public void Dispose() => _client.Dispose();

    private static JsonObject? ParseBody(string text) => text.Length == 0 ? null : JsonNode.Parse(text) as JsonObject;
}
