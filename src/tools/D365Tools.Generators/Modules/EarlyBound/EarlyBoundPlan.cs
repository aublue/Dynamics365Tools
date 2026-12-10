// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.Metadata;
using D365Tools.Generators.Metadata.Rules;

namespace D365Tools.Generators.Modules.EarlyBound;

/// <summary>A member of a generated enum.</summary>
internal sealed record EnumMemberPlan(string Name, int Value, string? Label);

/// <summary>A generated enum and its converter class; <paramref name="Description"/> is the summary as plain text.</summary>
internal sealed record EnumPlan(string Name, string ConverterName, string Summary, string Description, IReadOnlyList<EnumMemberPlan> Members);

/// <summary>A generated property; choice columns also have an enum and a raw accessor.</summary>
internal sealed record PropertyPlan(string Name, AttributeMetadata Attribute, EnumPlan? Enum, string? RawName);

/// <summary>A generated table class.</summary>
internal sealed record TablePlan(string ClassName, TableMetadata Table, IReadOnlyList<PropertyPlan> Properties);

/// <summary>A generated request and response class pair.</summary>
internal sealed record MessagePlan(string RequestName, string ResponseName, CustomApiMetadata Api);

/// <summary>Every type to generate, with final C# names.</summary>
internal sealed record EarlyBoundPlan(IReadOnlyList<TablePlan> Tables, IReadOnlyList<EnumPlan> Enums, IReadOnlyList<MessagePlan> Messages);

/// <summary>
/// Assigns C# names. Names are claimed in a fixed order (tables, global choices in use, local choices, custom
/// APIs; members by logical name), so the same snapshot always yields the same names.
/// </summary>
internal sealed class EarlyBoundPlanBuilder
{
    /// <summary>
    /// Members that a generated table class inherits or declares itself; a column with such a schema name gets a
    /// numeric suffix instead of hiding the member.
    /// </summary>
    internal static readonly string[] ReservedTableMembers =
    [
        "Id", "LogicalName", "Attributes", "EntityState", "FormattedValues", "RelatedEntities", "RowVersion",
        "KeyAttributes", "ExtensionData", "Item", "Contains", "GetAttributeValue", "SetAttributeValue", "ToEntity",
        "ToEntityReference", "GetFormattedAttributeValue", "GetRelatedEntity", "GetRelatedEntities",
        "SetRelatedEntity", "SetRelatedEntities", "Equals", "GetHashCode", "GetType", "ToString", "MemberwiseClone",
        "Finalize", "Fields", "LookupTargets", "Relationships", "Keys", "EntityLogicalName", "EntitySchemaName",
        "EntitySetName", "EntityTypeCode", "PrimaryIdAttribute", "PrimaryNameAttribute",
    ];

    private readonly NameScope _types = new();
    private readonly List<EnumPlan> _enums = [];
    private readonly MetadataSnapshot _snapshot;
    private readonly int _language;

    private EarlyBoundPlanBuilder(MetadataSnapshot snapshot, int language)
    {
        _snapshot = snapshot;
        _language = language;
    }

    /// <summary>Builds the plan for a snapshot.</summary>
    /// <param name="snapshot">The validated snapshot.</param>
    /// <param name="language">The LCID of the labels to use.</param>
    public static EarlyBoundPlan Build(MetadataSnapshot snapshot, int language) => new EarlyBoundPlanBuilder(snapshot, language).Build();

    private EarlyBoundPlan Build()
    {
        var classNames = _snapshot.Tables.ToDictionary(table => table.LogicalName, table => _types.Claim(CSharpNames.Pascal(table.SchemaName)));
        var used = _snapshot.Tables
            .SelectMany(table => table.Attributes)
            .Select(attribute => attribute.OptionSet)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        var global = _snapshot.OptionSets
            .Where(optionSet => used.Contains(optionSet.Name))
            .ToDictionary(optionSet => optionSet.Name, GlobalEnum);
        var tables = _snapshot.Tables.Select(table => Table(table, classNames[table.LogicalName], global)).ToArray();
        var messages = _snapshot.CustomApis.Select(Message).ToArray();
        return new EarlyBoundPlan(tables, _enums, messages);
    }

    private EnumPlan GlobalEnum(OptionSetMetadata optionSet)
    {
        var label = MetadataNames.Label(optionSet.DisplayName, _language) ?? optionSet.Name;
        return Enum(
            CSharpNames.Pascal(optionSet.Name),
            $"{CSharpNames.Xml(label)} (global choice <c>{optionSet.Name}</c>).",
            $"{label} (global choice {optionSet.Name}).",
            optionSet.Options);
    }

    private EnumPlan Enum(string name, string summary, string description, IReadOnlyList<OptionMetadata> options)
    {
        var members = new NameScope();
        var plan = new EnumPlan(
            _types.Claim(name),
            _types.Claim(name + "Converter"),
            summary,
            description,
            options
                .OrderBy(option => option.Value)
                .Select(option => (Option: option, Label: MetadataNames.Label(option.Labels, _language)))
                .Select(entry => new EnumMemberPlan(members.Claim(CSharpNames.FromLabel(entry.Label, entry.Option.Value)), entry.Option.Value, entry.Label))
                .ToArray());
        _enums.Add(plan);
        return plan;
    }

    private TablePlan Table(TableMetadata table, string className, Dictionary<string, EnumPlan> global)
    {
        var members = new NameScope([className, .. ReservedTableMembers]);
        var properties = new List<PropertyPlan>();
        foreach (var attribute in table.Attributes.OrderBy(attribute => attribute.LogicalName, StringComparer.Ordinal))
        {
            var name = members.Claim(CSharpNames.Pascal(attribute.SchemaName));
            if (!AttributeKinds.IsChoice(attribute.Type))
            {
                properties.Add(new PropertyPlan(name, attribute, null, null));
                continue;
            }

            var plan = attribute.OptionSet is { } optionSet
                ? global[optionSet]
                : Enum(
                    $"{className}_{name}",
                    $"Options of the column <c>{attribute.LogicalName}</c> of the table <c>{table.LogicalName}</c>.",
                    $"Options of the column {attribute.LogicalName} of the table {table.LogicalName}.",
                    attribute.Options!);
            properties.Add(new PropertyPlan(name, attribute, plan, members.Claim(name + "Raw")));
        }

        return new TablePlan(className, table, properties);
    }

    private MessagePlan Message(CustomApiMetadata api)
    {
        var name = CSharpNames.Pascal(api.UniqueName);
        return new MessagePlan(_types.Claim(name + "Request"), _types.Claim(name + "Response"), api);
    }
}
