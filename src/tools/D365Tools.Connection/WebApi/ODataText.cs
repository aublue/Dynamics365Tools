// SPDX-License-Identifier: AGPL-3.0-only

using System;

namespace D365Tools.Connection.WebApi;

/// <summary>Formats values for OData URLs.</summary>
internal static class ODataText
{
    /// <summary>Quotes a string literal: <c>it's</c> becomes <c>'it''s'</c>.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The literal.</returns>
    public static string Quote(string value) => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

    /// <summary>The path of a row: <c>accounts(00000000-…)</c>.</summary>
    /// <param name="entitySet">The entity set name.</param>
    /// <param name="id">The row id.</param>
    /// <returns>The path.</returns>
    public static string Row(string entitySet, Guid id) => entitySet + "(" + id.ToString("D") + ")";
}
