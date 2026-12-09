// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.Configuration;
using D365Tools.Generators.Metadata;
using D365Tools.Generators.Modules.EarlyBound;
using D365Tools.Generators.Output;

namespace D365Tools.Generators.Tests.Support;

/// <summary>Builds small in-memory snapshots and runs the early-bound C# module on them.</summary>
internal static class Snapshots
{
    public static IReadOnlyDictionary<int, string> Labels(params (int Language, string Label)[] labels) =>
        labels.ToDictionary(label => label.Language, label => label.Label);

    public static OptionMetadata Option(int value, string? label = null) =>
        new() { Value = value, Labels = label is null ? Labels() : Labels((1033, label)) };

    public static AttributeMetadata Attribute(string logicalName, AttributeType type, string? schemaName = null) => new()
    {
        LogicalName = logicalName,
        SchemaName = schemaName ?? logicalName,
        Type = type,
        RequiredLevel = RequiredLevel.None,
        DisplayName = Labels(),
        IsValidForCreate = true,
        IsValidForUpdate = true,
        IsValidForRead = true,
        IsCustom = false,
    };

    public static TableMetadata Table(string logicalName, params AttributeMetadata[] attributes) => new()
    {
        FormatVersion = 1,
        Kind = "table",
        LogicalName = logicalName,
        SchemaName = logicalName,
        EntitySetName = logicalName + "s",
        PrimaryIdAttribute = logicalName + "id",
        OwnershipType = OwnershipType.None,
        DisplayName = Labels(),
        DisplayCollectionName = Labels(),
        Attributes = [Attribute(logicalName + "id", AttributeType.UniqueIdentifier), .. attributes],
        Keys = [],
        OneToMany = [],
        ManyToOne = [],
        ManyToMany = [],
    };

    public static CustomApiMetadata Api(string uniqueName, params CustomApiField[] parameters) => new()
    {
        UniqueName = uniqueName,
        BindingType = CustomApiBinding.Global,
        IsFunction = false,
        RequestParameters = parameters,
        ResponseProperties = [],
    };

    public static MetadataSnapshot Of(params TableMetadata[] tables) => new("metadata", tables, [], []);

    /// <summary>Generates C# for a snapshot and returns the files by path below the output directory.</summary>
    public static Dictionary<string, string> Generate(MetadataSnapshot snapshot, int language = 1033, bool proxyTypes = true)
    {
        var config = new EarlyBoundConfig { Snapshot = "metadata", Tables = [], LabelLanguage = language };
        var csharp = new EarlyBoundCSharpConfig { Output = "out", Namespace = "Test.Model", ProxyTypesAssembly = proxyTypes };
        return new CSharpEarlyBoundModule(config, csharp)
            .Generate(new GenerationModel(null) { Metadata = snapshot })
            .ToDictionary(file => file.Path["out/".Length..], file => file.Content);
    }
}
