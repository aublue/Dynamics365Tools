// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Xrm.Sdk.Metadata;

namespace D365Tools.Connection.WebApi;

/// <summary>The column of a table as far as the JSON mapping needs it.</summary>
/// <param name="Name">The logical name.</param>
/// <param name="Type">The column type.</param>
/// <param name="TypeName">The column type name, for example <c>MultiSelectPicklistType</c>.</param>
internal sealed record ColumnShape(string Name, AttributeTypeCode Type, string? TypeName)
{
    /// <summary>Gets a value indicating whether the column is a lookup (lookup, customer or owner).</summary>
    public bool IsLookup => Type is AttributeTypeCode.Lookup or AttributeTypeCode.Customer or AttributeTypeCode.Owner;
}

/// <summary>The single-valued navigation property of a lookup for one target table.</summary>
/// <param name="Column">The lookup column.</param>
/// <param name="Target">The target table.</param>
/// <param name="NavigationProperty">The navigation property used in <c>@odata.bind</c>.</param>
internal sealed record LookupLink(string Column, string Target, string NavigationProperty);

/// <summary>A table as far as the JSON mapping needs it.</summary>
/// <param name="Name">The logical name.</param>
/// <param name="EntitySet">The entity set name.</param>
/// <param name="PrimaryId">The primary id column.</param>
/// <param name="Columns">The columns by logical name.</param>
/// <param name="Lookups">The navigation properties of the lookups.</param>
internal sealed record TableShape(string Name, string EntitySet, string PrimaryId, IReadOnlyDictionary<string, ColumnShape> Columns, IReadOnlyList<LookupLink> Lookups)
{
    /// <summary>Returns a column, or <see langword="null"/> when the table has no such column.</summary>
    /// <param name="name">The logical name.</param>
    /// <returns>The column.</returns>
    public ColumnShape? Column(string name) => Columns.GetValueOrDefault(name);

    /// <summary>
    /// The navigation property of a lookup for a target: the relationship to the target, else any relationship of the
    /// column (owner columns point to <c>owner</c>), else the column name.
    /// </summary>
    /// <param name="column">The lookup column.</param>
    /// <param name="target">The target table, or null for the first navigation property of the column.</param>
    /// <returns>The navigation property.</returns>
    public string NavigationProperty(string column, string? target)
    {
        var links = Lookups.Where(link => string.Equals(link.Column, column, StringComparison.Ordinal)).ToList();
        var exact = links.FirstOrDefault(link => string.Equals(link.Target, target, StringComparison.Ordinal));
        return (exact ?? links.FirstOrDefault())?.NavigationProperty ?? column;
    }
}

/// <summary>
/// The metadata the JSON mapping needs, read once per connection: the entity set names of all tables in one call, and
/// the columns and lookup navigation properties of a table in one call when the table is first used.
/// </summary>
internal sealed class MetadataCatalog
{
    private const string TableSelect =
        "?$select=LogicalName,EntitySetName,PrimaryIdAttribute"
        + "&$expand=Attributes($select=LogicalName,AttributeType,AttributeTypeName),"
        + "ManyToOneRelationships($select=ReferencingAttribute,ReferencedEntity,ReferencingEntityNavigationPropertyName)";

    private readonly WebApiTransport _transport;
    private readonly ConcurrentDictionary<string, Task<TableShape>> _tables = new(StringComparer.Ordinal);
    private Task<Dictionary<string, string>>? _entitySets;

    /// <summary>Creates the catalog.</summary>
    /// <param name="transport">The transport.</param>
    public MetadataCatalog(WebApiTransport transport)
    {
        _transport = transport;
    }

    /// <summary>Returns the shape of a table.</summary>
    /// <param name="table">The logical name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The shape.</returns>
    public async Task<TableShape> TableAsync(string table, CancellationToken cancellationToken)
    {
        try
        {
            return await _tables.GetOrAdd(table, name => LoadTableAsync(name, cancellationToken));
        }
        catch
        {
            // A failed load is not cached: the next call tries again.
            _tables.TryRemove(table, out _);
            throw;
        }
    }

    /// <summary>Returns the entity set name of a table.</summary>
    /// <param name="table">The logical name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The entity set name.</returns>
    /// <exception cref="D365Exception">The table does not exist (<see cref="ConnectionErrorKeys.WebApiTableUnknown"/>).</exception>
    public async Task<string> EntitySetAsync(string table, CancellationToken cancellationToken)
    {
        var sets = await (_entitySets ??= LoadEntitySetsAsync(cancellationToken));
        return sets.TryGetValue(table, out var set)
            ? set
            : throw new D365Exception(ConnectionErrorKeys.WebApiTableUnknown, new TranslationArgument("table", table));
    }

    /// <summary>Reads a table shape from an <c>EntityDefinitions</c> answer.</summary>
    /// <param name="body">The answer.</param>
    /// <returns>The shape.</returns>
    internal static TableShape ParseTable(JsonObject body)
    {
        var columns = Items(body, "Attributes")
            .Select(column => new ColumnShape(
                Text(column, "LogicalName")!,
                Enum.TryParse<AttributeTypeCode>(Text(column, "AttributeType"), out var type) ? type : AttributeTypeCode.Virtual,
                Text(column["AttributeTypeName"] as JsonObject, "Value")))
            .ToDictionary(column => column.Name, StringComparer.Ordinal);
        var lookups = Items(body, "ManyToOneRelationships")
            .Select(link => new LookupLink(Text(link, "ReferencingAttribute")!, Text(link, "ReferencedEntity")!, Text(link, "ReferencingEntityNavigationPropertyName")!))
            .ToList();
        return new TableShape(Text(body, "LogicalName")!, Text(body, "EntitySetName")!, Text(body, "PrimaryIdAttribute")!, columns, lookups);
    }

    private async Task<TableShape> LoadTableAsync(string table, CancellationToken cancellationToken)
    {
        var result = await _transport.SendAsync(new WebApiOperation(HttpMethod.Get, "EntityDefinitions(LogicalName=" + ODataText.Quote(table) + ")" + TableSelect), cancellationToken);
        return ParseTable(result.Body!);
    }

    private async Task<Dictionary<string, string>> LoadEntitySetsAsync(CancellationToken cancellationToken)
    {
        var result = await _transport.SendAsync(new WebApiOperation(HttpMethod.Get, "EntityDefinitions?$select=LogicalName,EntitySetName"), cancellationToken);
        return Items(result.Body!, "value")
            .Where(table => Text(table, "EntitySetName") is not null)
            .ToDictionary(table => Text(table, "LogicalName")!, table => Text(table, "EntitySetName")!, StringComparer.Ordinal);
    }

    private static IEnumerable<JsonObject> Items(JsonObject body, string name) =>
        (body[name] as JsonArray ?? []).OfType<JsonObject>();

    private static string? Text(JsonObject? node, string name) => (node?[name] as JsonValue)?.GetValue<string>();
}
