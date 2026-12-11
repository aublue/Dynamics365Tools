// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;

namespace D365Tools.Connection.WebApi;

/// <summary>One answer inside a <c>$batch</c> response.</summary>
/// <param name="Status">The HTTP status of the part.</param>
/// <param name="Body">The body text of the part.</param>
/// <param name="EntityId">The <c>OData-EntityId</c> header of the part, or <see langword="null"/>.</param>
internal sealed record WebApiBatchPart(HttpStatusCode Status, string Body, string? EntityId)
{
    /// <summary>Gets a value indicating whether the part succeeded.</summary>
    public bool Succeeded => (int)Status is >= 200 and < 300;
}

/// <summary>
/// Writes and reads the multipart bodies of the OData <c>$batch</c> endpoint. An atomic batch puts all operations
/// into one change set: the server runs them in one transaction and stops at the first failure.
/// </summary>
internal static class WebApiBatch
{
    private const string NewLine = "\r\n";
    private const string HttpPrefix = "HTTP/1.1 ";
    private const string EntityIdHeader = "OData-EntityId:";

    /// <summary>Writes the batch body.</summary>
    /// <param name="operations">The operations, in order.</param>
    /// <param name="apiRoot">The API root; operation paths are made absolute.</param>
    /// <param name="atomic">Whether the operations form one change set.</param>
    /// <param name="id">Makes the boundaries unique.</param>
    /// <returns>The body and the batch boundary.</returns>
    public static (string Body, string Boundary) Write(IReadOnlyList<WebApiOperation> operations, Uri apiRoot, bool atomic, string id)
    {
        var boundary = "batch_" + id;
        var text = new StringBuilder();
        if (atomic)
        {
            var changeset = "changeset_" + id;
            text.Append("--").Append(boundary).Append(NewLine)
                .Append("Content-Type: multipart/mixed; boundary=").Append(changeset).Append(NewLine).Append(NewLine);
            WriteParts(text, operations, apiRoot, changeset, withContentId: true);
            text.Append("--").Append(changeset).Append("--").Append(NewLine);
        }
        else
        {
            WriteParts(text, operations, apiRoot, boundary, withContentId: false);
        }

        text.Append("--").Append(boundary).Append("--").Append(NewLine);
        return (text.ToString(), boundary);
    }

    /// <summary>Reads the parts of a batch response, nested change sets included, in order.</summary>
    /// <param name="body">The response body.</param>
    /// <returns>The parts.</returns>
    public static IReadOnlyList<WebApiBatchPart> Read(string body)
    {
        var lines = body.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n');
        var parts = new List<WebApiBatchPart>();
        var index = 0;
        while (index < lines.Length)
        {
            index = lines[index].StartsWith(HttpPrefix, StringComparison.Ordinal) ? ReadPart(lines, index, parts) : index + 1;
        }

        return parts;
    }

    private static void WriteParts(StringBuilder text, IReadOnlyList<WebApiOperation> operations, Uri apiRoot, string boundary, bool withContentId)
    {
        for (var index = 0; index < operations.Count; index++)
        {
            text.Append("--").Append(boundary).Append(NewLine)
                .Append("Content-Type: application/http").Append(NewLine)
                .Append("Content-Transfer-Encoding: binary").Append(NewLine);
            if (withContentId)
            {
                text.Append("Content-ID: ").Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(NewLine);
            }

            text.Append(NewLine);
            WriteRequest(text, operations[index], apiRoot);
        }
    }

    private static void WriteRequest(StringBuilder text, WebApiOperation operation, Uri apiRoot)
    {
        text.Append(operation.Method.Method).Append(' ').Append(new Uri(apiRoot, operation.Path).AbsoluteUri).Append(" HTTP/1.1").Append(NewLine)
            .Append("Prefer: ").Append(WebApiTransport.PreferAnnotations).Append(NewLine);
        if (operation.IfMatch is { } ifMatch)
        {
            text.Append("If-Match: ").Append(ifMatch).Append(NewLine);
        }

        if (operation.Body is { } body)
        {
            text.Append("Content-Type: application/json").Append(NewLine).Append(NewLine).Append(body.ToJsonString()).Append(NewLine);
        }
        else
        {
            text.Append(NewLine);
        }
    }

    private static int ReadPart(string[] lines, int index, List<WebApiBatchPart> parts)
    {
        var status = (HttpStatusCode)int.Parse(lines[index].AsSpan(HttpPrefix.Length, 3), CultureInfo.InvariantCulture);
        string? entityId = null;
        index++;
        for (; index < lines.Length && lines[index].Length > 0; index++)
        {
            if (lines[index].StartsWith(EntityIdHeader, StringComparison.OrdinalIgnoreCase))
            {
                entityId = lines[index][EntityIdHeader.Length..].Trim();
            }
        }

        var body = new StringBuilder();
        for (; index < lines.Length && !lines[index].StartsWith("--", StringComparison.Ordinal); index++)
        {
            body.Append(lines[index]).Append('\n');
        }

        parts.Add(new WebApiBatchPart(status, body.ToString().Trim(), entityId));
        return index;
    }
}
