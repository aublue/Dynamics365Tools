// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using D365Tools.Generators.Configuration;
using D365Tools.Generators.Metadata;
using D365Tools.Generators.Modules.EarlyBound;
using D365Tools.Generators.Output;
using D365Tools.Generators.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Generators.Tests.Modules;

/// <summary>Cases the golden fixture does not contain; the bulk of the output is pinned by the golden files.</summary>
[TestClass]
public sealed class CSharpEarlyBoundModuleTests
{
    private static void AssertContains(string content, string expected) =>
        StringAssert.Contains(content, expected, StringComparison.Ordinal);

    private static void AssertLacks(string content, string unexpected) =>
        Assert.IsFalse(content.Contains(unexpected, StringComparison.Ordinal), $"Unexpected \"{unexpected}\" in:\n{content}");

    [TestMethod]
    public void Generate_WithoutSnapshot_ProducesNothing()
    {
        var module = new CSharpEarlyBoundModule(
            new EarlyBoundConfig { Snapshot = "metadata", Tables = [] },
            new EarlyBoundCSharpConfig { Output = "out", Namespace = "Test.Model" });

        Assert.AreEqual("out", module.OutputDirectory);
        Assert.IsEmpty(module.Generate(new GenerationModel(null)).ToArray());
    }

    [TestMethod]
    public void Generate_MinimalTable_HasNoOptionalSections()
    {
        var files = Snapshots.Generate(Snapshots.Of(Snapshots.Table("thing")));

        CollectionAssert.AreEqual(new[] { "EarlyBound.projitems", "ProxyTypes.g.cs", "Tables/Thing.g.cs" }, files.Keys.ToArray());
        var table = files["Tables/Thing.g.cs"];
        AssertContains(table, "/// <summary>thing (table <c>thing</c>, none).</summary>");
        AssertContains(table, "/// <summary>thingid (column <c>thingid</c>).</summary>");
        AssertLacks(table, "PrimaryNameAttribute");
        AssertLacks(table, "EntityTypeCode");
        AssertLacks(table, "LookupTargets");
        AssertLacks(table, "Relationships");
        AssertLacks(table, "Keys");
        AssertLacks(table, "ReferenceBy");
    }

    [TestMethod]
    public void Generate_ProxyTypesSwitchedOff_OmitsTheAttributeFile()
    {
        var files = Snapshots.Generate(Snapshots.Of(Snapshots.Table("thing")), proxyTypes: false);

        CollectionAssert.AreEqual(new[] { "EarlyBound.projitems", "Tables/Thing.g.cs" }, files.Keys.ToArray());
        AssertLacks(files["EarlyBound.projitems"], "ProxyTypes");
    }

    [TestMethod]
    public void Generate_ProjectFile_DerivesItsIdFromTheNamespace()
    {
        var first = Snapshots.Generate(Snapshots.Of(Snapshots.Table("thing")))["EarlyBound.projitems"];
        var second = Snapshots.Generate(Snapshots.Of(Snapshots.Table("other")))["EarlyBound.projitems"];

        Assert.AreEqual(Id(first), Id(second));
        Assert.IsTrue(Guid.TryParseExact(Id(first), "D", out var id));
        Assert.AreNotEqual(Guid.Empty, id);
        AssertContains(first, "<Import_RootNamespace>Test.Model</Import_RootNamespace>");
        Assert.IsTrue(GeneratedHeader.IsGenerated(first));

        static string Id(string content) => content.Split("<SharedGUID>")[1].Split("</SharedGUID>")[0];
    }

    [TestMethod]
    public void Generate_Labels_UseTheConfiguredLanguageWithFallback()
    {
        var table = Snapshots.Table("thing", Snapshots.Attribute("size", AttributeType.Picklist) with
        {
            DisplayName = Snapshots.Labels((1033, "Size"), (1031, "Größe")),
            Options =
            [
                new OptionMetadata { Value = 1, Labels = Snapshots.Labels((1033, "Small"), (1031, "Klein")) },
                new OptionMetadata { Value = 2, Labels = Snapshots.Labels((1033, "Large")) },
                new OptionMetadata { Value = 3, Labels = Snapshots.Labels() },
            ],
        }) with
        { DisplayName = Snapshots.Labels((1033, "Thing"), (1031, "Ding")) };

        var files = Snapshots.Generate(Snapshots.Of(table), language: 1031);

        AssertContains(files["Tables/Thing.g.cs"], "/// <summary>Ding (table <c>thing</c>, none).</summary>");
        AssertContains(files["Tables/Thing.g.cs"], "/// <summary>Größe (column <c>size</c>).</summary>");
        var options = files["OptionSets/Thing_Size.g.cs"];
        AssertContains(options, "/// <summary>Options of the column <c>size</c> of the table <c>thing</c>.</summary>");
        AssertContains(options, "/// <summary>Klein</summary>\n        Klein = 1,");
        AssertContains(options, "/// <summary>Large</summary>\n        Large = 2,");
        AssertContains(options, "/// <summary>Value3</summary>\n        Value3 = 3,");
    }

    [TestMethod]
    public void Generate_GlobalChoiceWithoutDisplayName_IsDescribedByItsName()
    {
        var snapshot = Snapshots.Of(Snapshots.Table("thing", Snapshots.Attribute("kind", AttributeType.Picklist) with { OptionSet = "acme_kind" })) with
        {
            OptionSets =
            [
                new OptionSetMetadata { Name = "acme_kind", DisplayName = Snapshots.Labels(), Options = [Snapshots.Option(2, "B"), Snapshots.Option(1, "A")] },
                new OptionSetMetadata { Name = "acme_other", DisplayName = Snapshots.Labels(), Options = [Snapshots.Option(1, "A")] },
            ],
        };

        var files = Snapshots.Generate(snapshot);

        CollectionAssert.AreEqual(
            new[] { "EarlyBound.projitems", "OptionSets/Acme_kind.g.cs", "ProxyTypes.g.cs", "Tables/Thing.g.cs" },
            files.Keys.ToArray());
        AssertContains(files["OptionSets/Acme_kind.g.cs"], "/// <summary>acme_kind (global choice <c>acme_kind</c>).</summary>");
        AssertContains(files["OptionSets/Acme_kind.g.cs"], "        A = 1,\n        /// <summary>B</summary>\n        B = 2,");
    }

    [TestMethod]
    public void Generate_ColumnNamedLikeAnInheritedOrGeneratedMember_GetsASuffix()
    {
        var attributes = EarlyBoundPlanBuilder.ReservedTableMembers
            .Append("Thing")
            .Select(name => Snapshots.Attribute("x_" + name.ToLowerInvariant(), AttributeType.Text, name))
            .ToArray();

        var table = Snapshots.Generate(Snapshots.Of(Snapshots.Table("thing", attributes)))["Tables/Thing.g.cs"];

        foreach (var name in EarlyBoundPlanBuilder.ReservedTableMembers.Append("Thing"))
        {
            AssertContains(table, $"public string {name}_2\n");
            AssertContains(table, $"public const string {name}_2 = \"x_{name.ToLowerInvariant()}\";");
        }
    }

    [TestMethod]
    public void ReservedTableMembers_CoverTheMembersOfEntityAndTheGeneratedOnes()
    {
        string[] expected =
        [
            "Id", "LogicalName", "Attributes", "EntityState", "FormattedValues", "RelatedEntities", "RowVersion",
            "KeyAttributes", "ExtensionData", "Item", "Contains", "GetAttributeValue", "SetAttributeValue", "ToEntity",
            "ToEntityReference", "GetFormattedAttributeValue", "GetRelatedEntity", "GetRelatedEntities",
            "SetRelatedEntity", "SetRelatedEntities", "Equals", "GetHashCode", "GetType", "ToString", "MemberwiseClone",
            "Finalize", "Fields", "LookupTargets", "Relationships", "Keys", "EntityLogicalName", "EntitySchemaName",
            "EntitySetName", "EntityTypeCode", "PrimaryIdAttribute", "PrimaryNameAttribute",
        ];

        CollectionAssert.AreEquivalent(expected, EarlyBoundPlanBuilder.ReservedTableMembers);
    }

    [TestMethod]
    public void Generate_NameClashes_AreResolvedInAFixedOrder()
    {
        var choice = Snapshots.Attribute("b_state", AttributeType.State, "State") with { Options = [Snapshots.Option(0, "On"), Snapshots.Option(1, "on")] };
        var raw = Snapshots.Attribute("c_raw", AttributeType.Text, "StateRaw");
        var twin = Snapshots.Attribute("a_state", AttributeType.Text, "state");
        var lookup = Snapshots.Attribute("d_thing", AttributeType.Lookup, "Owner") with { Targets = ["owner", "Owner_2x", "account"] };
        var first = Snapshots.Table("thing", choice, raw, twin, lookup) with
        {
            Keys = [new KeyMetadata { LogicalName = "k1", SchemaName = "Keys", Attributes = ["a_state"] }, new KeyMetadata { LogicalName = "k0", SchemaName = "keys", Attributes = ["c_raw"] }],
            ManyToMany = [new ManyToManyMetadata { SchemaName = "relationships", IntersectTable = "i", OtherTable = "o" }],
        };
        var second = Snapshots.Table("thing2") with { SchemaName = "Thing" };
        var snapshot = Snapshots.Of(first, second) with { CustomApis = [Snapshots.Api("thing"), Snapshots.Api("Thing")] };

        var files = Snapshots.Generate(snapshot);

        CollectionAssert.AreEqual(
            new[]
            {
                "EarlyBound.projitems", "Messages/ThingRequest.g.cs", "Messages/ThingRequest_2.g.cs", "OptionSets/Thing_State_2.g.cs", "ProxyTypes.g.cs",
                "Tables/Thing.g.cs", "Tables/Thing_2.g.cs",
            },
            files.Keys.ToArray());
        var table = files["Tables/Thing.g.cs"];
        AssertContains(table, "public const string State = \"a_state\";");
        AssertContains(table, "public const string State_2 = \"b_state\";");
        AssertContains(table, "public const string StateRaw = \"c_raw\";");
        AssertContains(table, "public Thing_State_2? State_2\n");
        AssertContains(table, "OptionSetValue State_2Raw\n");
        AssertContains(table, "public const string Owner_2 = \"owner\";");
        AssertContains(table, "public const string Owner_2x = \"Owner_2x\";");
        AssertContains(table, "public const string Account = \"account\";");
        AssertContains(table, "public const string Keys_2 = \"k0\";");
        AssertContains(table, "public const string Keys_3 = \"k1\";");
        AssertContains(table, "ReferenceByKeys_2(string @c_raw)");
        AssertContains(table, "public const string Relationships_2 = \"relationships\";");
        var options = files["OptionSets/Thing_State_2.g.cs"];
        AssertContains(options, "On = 0,");
        AssertContains(options, "On_2 = 1,");
        AssertContains(options, "public static class Thing_State_2Converter");
        AssertContains(files["Tables/Thing_2.g.cs"], "public partial class Thing_2 :");
        AssertContains(files["Messages/ThingRequest_2.g.cs"], "public partial class ThingResponse_2 :");
        AssertContains(files["Messages/ThingRequest_2.g.cs"], "public const string MessageName = \"Thing\";");
    }

    [TestMethod]
    public void Generate_ColumnValidity_DecidesSettersAndRemarks()
    {
        var hidden = Snapshots.Attribute("hidden", AttributeType.Text) with { IsValidForCreate = false, IsValidForUpdate = false, IsValidForRead = false };
        var createOnly = Snapshots.Attribute("createonly", AttributeType.WholeNumber) with { IsValidForUpdate = false, IsValidForRead = false };
        var updateOnly = Snapshots.Attribute("updateonly", AttributeType.Status) with { IsValidForCreate = false, Options = [Snapshots.Option(1, "A")] };
        var readOnly = Snapshots.Attribute("readonly", AttributeType.MultiSelect) with { IsValidForCreate = false, IsValidForUpdate = false, Options = [Snapshots.Option(1, "A")] };

        var table = Snapshots.Generate(Snapshots.Of(Snapshots.Table("thing", hidden, createOnly, updateOnly, readOnly)))["Tables/Thing.g.cs"];

        AssertContains(table, "<remarks>Type string; required level none; valid for nothing.</remarks>");
        AssertContains(table, "get { return GetAttributeValue<string>(Fields.Hidden); }\n        }");
        AssertContains(table, "<remarks>Type integer; required level none; valid for create.</remarks>");
        AssertContains(table, "set { SetAttributeValue(Fields.Createonly, value); }");
        AssertContains(table, "<remarks>Type status; required level none; valid for update, read.</remarks>");
        AssertContains(table, "set { UpdateonlyRaw = Thing_UpdateonlyConverter.ToSdk(value); }");
        AssertContains(table, "set { SetAttributeValue(Fields.Updateonly, value); }");
        AssertContains(table, "<remarks>Type multiSelect; required level none; valid for read.</remarks>");
        AssertContains(table, "get { return Thing_ReadonlyConverter.FromSdk(ReadonlyRaw); }\n        }");
        AssertContains(table, "get { return GetAttributeValue<global::Microsoft.Xrm.Sdk.OptionSetValueCollection>(Fields.Readonly); }\n        }");
    }

    [TestMethod]
    public void Generate_PrimaryKeyColumn_AlwaysSetsTheId()
    {
        var table = Snapshots.Table("thing");
        table = table with { Attributes = [table.Attributes[0] with { IsValidForCreate = false, IsValidForUpdate = false }] };

        var content = Snapshots.Generate(Snapshots.Of(table))["Tables/Thing.g.cs"];

        AssertContains(content, "set { Id = value.GetValueOrDefault(); }");
    }

    [TestMethod]
    public void Generate_CustomApiWithoutParametersOrPrefix_HasEmptyClasses()
    {
        var api = Snapshots.Api("Ping") with { BindingType = CustomApiBinding.EntityCollection, BoundTable = "thing", IsFunction = true };

        var content = Snapshots.Generate(Snapshots.Of() with { CustomApis = [api] })["Messages/PingRequest.g.cs"];

        AssertContains(content, "/// <summary>Request of the custom API <c>Ping</c> (function bound to entityCollection <c>thing</c>).</summary>");
        AssertContains(content, "DataContract(Namespace = \"http://schemas.microsoft.com/xrm/2011/Ping/\")]");
        AssertLacks(content, "ParameterNames");
        AssertLacks(content, "ResultNames");
        AssertLacks(content, "Target");
        AssertContains(content, "public partial class PingResponse : global::Microsoft.Xrm.Sdk.OrganizationResponse\n    {\n    }");
    }

    [TestMethod]
    public void Generate_CustomApiMembersNamedLikeInheritedOnes_GetASuffix()
    {
        string[] request = ["Parameters", "RequestName", "RequestId", "ExtensionData", "Item", "ParameterNames", "MessageName", "PingRequest"];
        string[] response = ["Results", "ResponseName", "ExtensionData", "Item", "ResultNames", "PingResponse"];
        var api = Snapshots.Api("ping", request.Select(Field).ToArray()) with { ResponseProperties = response.Select(Field).ToArray() };

        var content = Snapshots.Generate(Snapshots.Of() with { CustomApis = [api] })["Messages/PingRequest.g.cs"];

        var classes = content.Split("public partial class PingResponse");
        AssertSuffixed(classes[0], request);
        AssertSuffixed(classes[1], response);

        static void AssertSuffixed(string content, string[] names)
        {
            foreach (var name in names)
            {
                AssertContains(content, $"public const string {name}_2 = \"{name}\";");
                AssertContains(content, $"public string {name}_2\n");
            }
        }

        static CustomApiField Field(string name) => new() { UniqueName = name, Type = CustomApiFieldType.Text };
    }
}
