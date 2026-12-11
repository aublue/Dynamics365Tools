// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json.Nodes;

namespace D365Tools.Connection.WebApi;

/// <summary>One Web API call: method, path relative to the API root, optional JSON body and optional <c>If-Match</c> header.</summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Path">The path and query relative to the API root, for example <c>accounts(…)</c>.</param>
/// <param name="Body">The JSON body, or <see langword="null"/>.</param>
/// <param name="IfMatch">The <c>If-Match</c> header value, or <see langword="null"/>.</param>
internal sealed record WebApiOperation(HttpMethod Method, string Path, JsonNode? Body = null, string? IfMatch = null)
{
    /// <summary>Gets further request headers (for example <c>MSCRM.MergeLabels</c>); only sent outside of batches.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Headers { get; init; } = [];

    /// <summary>The <c>If-Match</c> value that makes <c>PATCH</c> an update only (no upsert).</summary>
    public const string AnyVersion = "*";
}

/// <summary>The successful answer of a Web API call.</summary>
/// <param name="Body">The JSON body, or <see langword="null"/> for an empty answer.</param>
/// <param name="EntityId">The id from the <c>OData-EntityId</c> header, or <see langword="null"/>.</param>
internal sealed record WebApiResult(JsonObject? Body, Guid? EntityId)
{
    /// <summary>Gets an empty answer.</summary>
    public static WebApiResult Empty { get; } = new(null, null);

    /// <summary>Reads the id from an <c>OData-EntityId</c> URL such as <c>…/accounts(00000000-…)</c>.</summary>
    /// <param name="entityId">The header value, or <see langword="null"/>.</param>
    /// <returns>The id, or <see langword="null"/>.</returns>
    public static Guid? ParseEntityId(string? entityId)
    {
        var open = entityId?.LastIndexOf('(') ?? -1;
        return open < 0 || !Guid.TryParse(entityId!.AsSpan(open + 1).TrimEnd(')'), out var id) ? null : id;
    }
}
