// SPDX-License-Identifier: MIT

using System;
using D365Tools.Runtime.Errors;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Runtime.Plugins;

/// <summary>Converts rows of the context to early-bound types after checking the table.</summary>
internal static class RowConverter
{
    /// <summary>Returns the logical name of an early-bound type.</summary>
    public static string LogicalNameOf<TEntity>()
        where TEntity : Entity, new()
    {
        return new TEntity().LogicalName;
    }

    /// <summary>
    /// Returns the row as <typeparamref name="TEntity"/>. A row that already has the type is returned as it is; any
    /// other row is converted with the SDK, which shares the attribute collection, so changes to the result reach
    /// the context.
    /// </summary>
    public static TEntity Convert<TEntity>(Entity row, Func<string, string, D365Error> wrongTable)
        where TEntity : Entity, new()
    {
        if (row is TEntity typed)
        {
            return typed;
        }

        var expected = LogicalNameOf<TEntity>();
        if (!string.Equals(row.LogicalName, expected, StringComparison.Ordinal))
        {
            throw new D365Exception(wrongTable(expected, row.LogicalName));
        }

        return row.ToEntity<TEntity>();
    }
}
