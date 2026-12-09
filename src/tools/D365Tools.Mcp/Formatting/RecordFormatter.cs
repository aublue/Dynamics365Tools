// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using D365Tools.Mcp.Safeguards;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Mcp.Formatting;

/// <summary>The compact JSON form of a record and whether long texts were shortened.</summary>
/// <param name="Record">The record.</param>
/// <param name="Truncated">At least one text value was shortened.</param>
internal sealed record FormattedRecord(JsonObject Record, bool Truncated);

/// <summary>
/// Turns a Dataverse record into compact JSON: <c>_id</c>, then only the requested columns; nulls are omitted;
/// lookups become <c>{id, table, name}</c>, choices <c>{value, label}</c>, money a number, dates ISO 8601 UTC.
/// Formatted values of other columns are added under <c>_formatted</c> only on request. Denied columns never
/// appear, even when Dataverse returns them.
/// </summary>
internal sealed class RecordFormatter
{
    /// <summary>Texts longer than this are cut and end with <see cref="TruncationMarker"/>.</summary>
    public const int MaxTextLength = 2000;

    /// <summary>Appended to a shortened text.</summary>
    public const string TruncationMarker = "…[truncated]";

    /// <summary>Key of the record id.</summary>
    public const string IdKey = "_id";

    /// <summary>Key of the formatted values.</summary>
    public const string FormattedKey = "_formatted";

    private const string PartyColumn = "partyid";

    private readonly AccessPolicy _access;

    public RecordFormatter(AccessPolicy access)
    {
        _access = access ?? throw new ArgumentNullException(nameof(access));
    }

    /// <summary>Formats a record.</summary>
    /// <param name="entity">The record.</param>
    /// <param name="columns">The columns in output order; null takes every returned column.</param>
    /// <param name="formattedValues">Adds <c>_formatted</c>.</param>
    /// <returns>The formatted record.</returns>
    public FormattedRecord Format(Entity entity, IReadOnlyList<string>? columns, bool formattedValues)
    {
        var run = new Run();
        var record = new JsonObject();
        if (entity.Id != Guid.Empty)
        {
            record[IdKey] = entity.Id.ToString();
        }

        var formatted = new JsonObject();
        foreach (var key in columns ?? ReturnedColumns(entity))
        {
            AddColumn(entity, key, record, formatted, run);
        }

        if (formattedValues && formatted.Count > 0)
        {
            record[FormattedKey] = formatted;
        }

        return new FormattedRecord(record, run.Truncated);
    }

    // Dataverse always returns the primary key column; it is already the _id.
    private static List<string> ReturnedColumns(Entity entity) =>
        [.. entity.Attributes.Where(pair => !(pair.Value is Guid id && id == entity.Id)).Select(pair => pair.Key)];

    private void AddColumn(Entity entity, string key, JsonObject record, JsonObject formatted, Run run)
    {
        var raw = entity.Attributes.TryGetValue(key, out var found) ? found : null;
        var (table, column, value) = raw is AliasedValue aliased
            ? (aliased.EntityLogicalName, aliased.AttributeLogicalName, aliased.Value)
            : (entity.LogicalName, key, raw);
        if (value is null || _access.IsColumnDenied(table, column))
        {
            return;
        }

        var label = entity.FormattedValues.TryGetValue(key, out var text) ? text : null;
        record[key] = Convert(value, label, run);
        if (label is not null && !HasLabelInline(value))
        {
            formatted[key] = run.Text(label);
        }
    }

    private static bool HasLabelInline(object value) =>
        value is OptionSetValue or OptionSetValueCollection or EntityReference or EntityCollection;

    private static JsonNode? Convert(object value, string? label, Run run) => value switch
    {
        EntityReference reference => Lookup(reference),
        OptionSetValue option => Choice(option.Value, label),
        OptionSetValueCollection options => Choices(options, label),
        Money money => JsonValue.Create(money.Value),
        EntityCollection parties => Parties(parties),
        string text => run.Text(text),
        _ => Scalar(value),
    };

    private static JsonNode? Scalar(object value) => value switch
    {
        DateTime date => JsonValue.Create(date.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)),
        Guid guid => JsonValue.Create(guid.ToString()),
        byte[] bytes => new JsonObject { ["binaryLength"] = bytes.Length },
        bool or int or long or double or decimal or float => JsonSerializer.SerializeToNode(value, value.GetType()),
        _ => JsonValue.Create(System.Convert.ToString(value, CultureInfo.InvariantCulture)),
    };

    private static JsonObject Lookup(EntityReference reference)
    {
        var lookup = new JsonObject { ["id"] = reference.Id.ToString(), ["table"] = reference.LogicalName };
        if (reference.Name is not null)
        {
            lookup["name"] = reference.Name;
        }

        return lookup;
    }

    private static JsonObject Choice(int value, string? label)
    {
        var choice = new JsonObject { ["value"] = value };
        if (label is not null)
        {
            choice["label"] = label;
        }

        return choice;
    }

    private static JsonArray Choices(OptionSetValueCollection options, string? label)
    {
        // Dataverse joins the labels of a multi-select choice with "; " in the order of the values.
        var labels = label?.Split("; ") ?? [];
        var paired = labels.Length == options.Count;
        return [.. options.Select((option, index) => (JsonNode)Choice(option.Value, paired ? labels[index] : null))];
    }

    private static JsonArray Parties(EntityCollection parties) =>
        [.. parties.Entities
            .Select(party => party.GetAttributeValue<EntityReference>(PartyColumn))
            .Where(reference => reference is not null)
            .Select(reference => (JsonNode)Lookup(reference))];

    private sealed class Run
    {
        public bool Truncated { get; private set; }

        public JsonValue Text(string text)
        {
            if (text.Length <= MaxTextLength)
            {
                return JsonValue.Create(text);
            }

            Truncated = true;
            return JsonValue.Create(text[..MaxTextLength] + TruncationMarker);
        }
    }
}
