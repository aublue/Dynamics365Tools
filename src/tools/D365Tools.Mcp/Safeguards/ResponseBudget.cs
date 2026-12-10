// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using D365Tools.Mcp.Formatting;

namespace D365Tools.Mcp.Safeguards;

/// <summary>
/// Limits the size of a response in characters of its JSON text. Records are taken in order while they fit next to
/// the envelope; at least one record is always taken so that paging makes progress.
/// </summary>
internal sealed class ResponseBudget
{
    public ResponseBudget(int characters)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(characters);
        Characters = characters;
    }

    /// <summary>Gets the budget in characters.</summary>
    public int Characters { get; }

    /// <summary>Returns whether a response of the given size fits.</summary>
    /// <param name="length">The size in characters.</param>
    /// <returns><see langword="true"/> when it fits.</returns>
    public bool Allows(int length) => length <= Characters;

    /// <summary>Returns how many of the records fit.</summary>
    /// <param name="records">The candidate records in output order.</param>
    /// <param name="envelopeLength">The size of the response without records.</param>
    /// <returns>The number of records to take.</returns>
    public int Fit(IReadOnlyList<JsonNode> records, int envelopeLength)
    {
        ArgumentNullException.ThrowIfNull(records);
        var used = envelopeLength;
        for (var index = 0; index < records.Count; index++)
        {
            // Each record after the first needs a separating comma.
            used += McpJson.Text(records[index]).Length + (index > 0 ? 1 : 0);
            if (used > Characters)
            {
                return Math.Max(index, 1);
            }
        }

        return records.Count;
    }
}
