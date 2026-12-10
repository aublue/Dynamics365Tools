// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Testing.Data.Query;

/// <summary>A row of the main table with the joined rows of its link entities (by alias; null for an outer join without match).</summary>
internal sealed class QueryRow
{
    private readonly Dictionary<string, Entity?> _linked;

    public QueryRow(Entity root)
        : this(root, new Dictionary<string, Entity?>(StringComparer.Ordinal))
    {
    }

    private QueryRow(Entity root, Dictionary<string, Entity?> linked)
    {
        Root = root;
        _linked = linked;
    }

    public Entity Root { get; }

    public Entity? Linked(string alias)
    {
        return _linked[alias];
    }

    public QueryRow With(string alias, Entity? linked)
    {
        return new QueryRow(Root, new Dictionary<string, Entity?>(_linked, StringComparer.Ordinal) { [alias] = linked });
    }

    /// <summary>The row a condition refers to: the main row for no name or the main table name, else a link alias.</summary>
    public Entity? Resolve(string? entityName)
    {
        if (entityName is null || entityName.Length == 0 || entityName == Root.LogicalName)
        {
            return Root;
        }

        return _linked.TryGetValue(entityName, out var linked)
            ? linked
            : throw Faults.InvalidArgument(Faults.Format("The condition refers to the unknown link entity alias '{0}'.", entityName));
    }
}
