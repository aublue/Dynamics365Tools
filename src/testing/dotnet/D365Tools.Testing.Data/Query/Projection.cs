// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Linq;
using D365Tools.Testing.Data.Storage;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Testing.Data.Query;

/// <summary>Builds result rows that hold only the requested columns, like Dataverse (null values are left out).</summary>
internal static class Projection
{
    public static Entity Project(Entity row, ColumnSet columns, string primaryIdAttribute)
    {
        var result = new Entity(row.LogicalName, row.Id);
        result[primaryIdAttribute] = row.Id;
        foreach (var column in Columns(row, columns))
        {
            result[column.Key] = RowCopy.Value(column.Value);
        }

        return result;
    }

    public static IEnumerable<KeyValuePair<string, object>> Columns(Entity row, ColumnSet columns)
    {
        return row.Attributes.Where(attribute => attribute.Value is not null && (columns.AllColumns || columns.Columns.Contains(attribute.Key)));
    }
}
