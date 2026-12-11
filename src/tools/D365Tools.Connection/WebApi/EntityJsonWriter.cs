// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Connection.WebApi;

/// <summary>
/// Writes the columns of an <see cref="Entity"/> as a Web API JSON body: lookups become
/// <c>navigation@odata.bind</c> references with the entity set of the target, choices their number, multi-select
/// choices a comma-separated list, money its amount and date-times UTC ISO 8601 text.
/// </summary>
internal sealed class EntityJsonWriter
{
    private static readonly Dictionary<Type, Func<object, JsonNode?>> Scalars = new()
    {
        [typeof(string)] = value => JsonValue.Create((string)value),
        [typeof(bool)] = value => JsonValue.Create((bool)value),
        [typeof(int)] = value => JsonValue.Create((int)value),
        [typeof(long)] = value => JsonValue.Create((long)value),
        [typeof(decimal)] = value => JsonValue.Create((decimal)value),
        [typeof(double)] = value => JsonValue.Create((double)value),
        [typeof(Guid)] = value => JsonValue.Create(((Guid)value).ToString("D")),
        [typeof(DateTime)] = value => JsonValue.Create(Utc((DateTime)value).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)),
        [typeof(byte[])] = value => JsonValue.Create(Convert.ToBase64String((byte[])value)),
        [typeof(OptionSetValue)] = value => JsonValue.Create(((OptionSetValue)value).Value),
        [typeof(Money)] = value => JsonValue.Create(((Money)value).Value),
        [typeof(OptionSetValueCollection)] = value => JsonValue.Create(string.Join(",", ((OptionSetValueCollection)value).Select(option => option.Value.ToString(CultureInfo.InvariantCulture)))),
    };

    private readonly MetadataCatalog _catalog;

    /// <summary>Creates the writer.</summary>
    /// <param name="catalog">The metadata of the connection.</param>
    public EntityJsonWriter(MetadataCatalog catalog)
    {
        _catalog = catalog;
    }

    /// <summary>
    /// Writes the columns of a row. Cleared lookups are not part of the body: the Web API of 9.1 refuses a null
    /// <c>@odata.bind</c>, so they are returned as navigation properties whose reference is deleted separately.
    /// </summary>
    /// <param name="entity">The row.</param>
    /// <param name="table">The shape of its table.</param>
    /// <param name="cancellationToken">Cancels metadata calls.</param>
    /// <returns>The JSON body and the navigation properties of cleared lookups.</returns>
    /// <exception cref="D365Exception">A value has a type the Web API cannot take (<see cref="ConnectionErrorKeys.WebApiValueUnsupported"/>).</exception>
    public async Task<(JsonObject Body, IReadOnlyList<string> Cleared)> WriteAsync(Entity entity, TableShape table, CancellationToken cancellationToken)
    {
        var body = new JsonObject();
        var cleared = new List<string>();
        foreach (var (column, value) in entity.Attributes)
        {
            if (value is EntityReference reference)
            {
                var set = await _catalog.EntitySetAsync(reference.LogicalName, cancellationToken);
                body[table.NavigationProperty(column, reference.LogicalName) + "@odata.bind"] = "/" + ODataText.Row(set, reference.Id);
            }
            else if (value is null && table.Column(column) is { IsLookup: true })
            {
                // Deleting the reference of any navigation property of the column clears it.
                cleared.Add(table.NavigationProperty(column, string.Empty));
            }
            else
            {
                body[column] = Scalar(column, value);
            }
        }

        return (body, cleared);
    }

    /// <summary>Unspecified date-times are taken as UTC, like the server does; local ones are converted.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The UTC value.</returns>
    internal static DateTime Utc(DateTime value) =>
        value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc);

    /// <summary>Writes a scalar value; <see langword="null"/> stays null.</summary>
    /// <param name="column">The column or parameter name (for the error).</param>
    /// <param name="value">The value.</param>
    /// <returns>The JSON value.</returns>
    /// <exception cref="D365Exception">The type cannot be written (<see cref="ConnectionErrorKeys.WebApiValueUnsupported"/>).</exception>
    internal static JsonNode? Scalar(string column, object? value) =>
        value is null ? null
            : Scalars.TryGetValue(value.GetType(), out var write) ? write(value)
            : throw new D365Exception(
                ConnectionErrorKeys.WebApiValueUnsupported,
                new TranslationArgument("column", column),
                new TranslationArgument("type", value.GetType().Name));
}
