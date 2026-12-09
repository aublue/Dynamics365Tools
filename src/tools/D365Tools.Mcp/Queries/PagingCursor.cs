// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Buffers.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using D365Tools.Runtime.Errors;

namespace D365Tools.Mcp.Queries;

/// <summary>
/// Where the next call continues: the Dataverse page, the paging cookie that requests it, how many rows of that
/// page were already returned (when the response budget cut a page) and the page size. Opaque to clients.
/// </summary>
/// <param name="Page">The page number, starting at 1.</param>
/// <param name="Cookie">The paging cookie of the previous page; null for page 1.</param>
/// <param name="Skip">Rows of the page that were already returned.</param>
/// <param name="PageSize">The page size the cursor was created with.</param>
internal sealed record PagingCursor(
    [property: JsonPropertyName("p")] int Page,
    [property: JsonPropertyName("c")] string? Cookie,
    [property: JsonPropertyName("s")] int Skip,
    [property: JsonPropertyName("n")] int PageSize)
{
    /// <summary>Encodes the cursor as base64url text.</summary>
    /// <returns>The cursor text.</returns>
    public string Encode() => Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(this));

    /// <summary>Decodes a cursor.</summary>
    /// <param name="text">The cursor text.</param>
    /// <param name="maxPageSize">The highest page size that is allowed.</param>
    /// <returns>The cursor.</returns>
    /// <exception cref="D365Exception"><see cref="McpErrorKeys.CursorInvalid"/>.</exception>
    public static PagingCursor Decode(string text, int maxPageSize)
    {
        PagingCursor? cursor;
        try
        {
            cursor = JsonSerializer.Deserialize<PagingCursor>(Base64Url.DecodeFromChars(text));
        }
        catch (Exception exception) when (exception is FormatException or JsonException)
        {
            throw new D365Exception(new D365Error(McpErrorKeys.CursorInvalid), exception);
        }

        return cursor is not null && cursor.IsValid(maxPageSize)
            ? cursor
            : throw new D365Exception(McpErrorKeys.CursorInvalid);
    }

    private bool IsValid(int maxPageSize) =>
        Page >= 1 && PageSize >= 1 && PageSize <= maxPageSize && Skip >= 0 && Skip < PageSize;
}
