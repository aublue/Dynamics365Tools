// SPDX-License-Identifier: AGPL-3.0-only

using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Tools;

namespace D365Tools.Mcp.Metadata;

/// <summary>Metadata access for tools: access policy first, then existence with suggestions, then the details.</summary>
internal static class MetadataLookup
{
    /// <summary>Creates a validator over the current index.</summary>
    /// <param name="context">The call context.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The validator.</returns>
    public static async Task<QueryValidator> ValidatorAsync(ToolContext context, CancellationToken cancellationToken) =>
        new(await context.Metadata.GetIndexAsync(context.Reader, cancellationToken), context.Settings.Access);

    /// <summary>Returns the full description of an allowed, existing table.</summary>
    /// <param name="context">The call context.</param>
    /// <param name="table">The logical name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The table and the validator that found it.</returns>
    /// <exception cref="Runtime.Errors.D365Exception">The table is denied or unknown.</exception>
    public static async Task<(TableInfo Table, QueryValidator Validator)> TableAsync(ToolContext context, string table, CancellationToken cancellationToken)
    {
        context.Settings.Access.EnsureTable(table);
        var validator = await ValidatorAsync(context, cancellationToken);
        var name = validator.Table(table).Name;
        return ((await context.Metadata.GetTableAsync(context.Reader, name, cancellationToken))!, validator);
    }
}
