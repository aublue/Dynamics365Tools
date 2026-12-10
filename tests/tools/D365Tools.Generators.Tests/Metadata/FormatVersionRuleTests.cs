// SPDX-License-Identifier: AGPL-3.0-only

using System.Linq;
using D365Tools.Generators.Metadata;
using D365Tools.Generators.Metadata.Rules;
using D365Tools.Generators.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Generators.Tests.Metadata;

/// <summary>Version gates the golden fixture does not cover one by one.</summary>
[TestClass]
public sealed class FormatVersionRuleTests
{
    private static readonly FormMetadata Form = new() { Id = "00000000-0000-0000-0000-000000000001", Name = "Form", Type = FormType.Main, Tabs = [] };

    private static string[] Check(TableMetadata table) =>
        new FormatVersionRule().Check(Snapshots.Of(table)).Select(diagnostic => diagnostic.ToString()).ToArray();

    private static TableMetadata[] Version2Tables() =>
    [
        Snapshots.Table("thing") with { Forms = [Form] },
        Snapshots.Table("thing") with { OneToMany = [new OneToManyMetadata { SchemaName = "r", ReferencingTable = "other", ReferencingAttribute = "x", NavigationProperty = "n" }] },
        Snapshots.Table("thing") with { ManyToOne = [new ManyToOneMetadata { SchemaName = "r", ReferencedTable = "other", ReferencingAttribute = "x", NavigationProperty = "n" }] },
        Snapshots.Table("thing") with { ManyToMany = [new ManyToManyMetadata { SchemaName = "r", IntersectTable = "i", OtherTable = "other", NavigationProperty = "n" }] },
    ];

    [TestMethod]
    public void Check_Version1FileWithAVersion2Feature_IsReported()
    {
        foreach (var table in Version2Tables())
        {
            CollectionAssert.AreEqual(
                new[] { "metadata/tables/thing.json: error generator.metadata.invalid: The file uses forms or navigation properties, which need format version 2; it has version 1." },
                Check(table));
        }
    }

    [TestMethod]
    public void Check_Version2FileWithVersion2Features_IsAccepted()
    {
        foreach (var table in Version2Tables())
        {
            Assert.IsEmpty(Check(table with { FormatVersion = 2 }));
        }
    }

    [TestMethod]
    public void Check_Version1FileWithoutVersion2Features_IsAccepted()
    {
        var table = Snapshots.Table("thing") with
        {
            OneToMany = [new OneToManyMetadata { SchemaName = "r", ReferencingTable = "other", ReferencingAttribute = "x" }],
            ManyToOne = [new ManyToOneMetadata { SchemaName = "r", ReferencedTable = "other", ReferencingAttribute = "x" }],
            ManyToMany = [new ManyToManyMetadata { SchemaName = "r", IntersectTable = "i", OtherTable = "other" }],
        };

        Assert.IsEmpty(Check(table));
    }
}
