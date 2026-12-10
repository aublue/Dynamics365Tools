// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.Metadata;
using D365Tools.Generators.Modules.EarlyBound;
using D365Tools.Generators.Output;
using D365Tools.Generators.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Generators.Tests.Modules;

/// <summary>Cases the golden fixture does not contain; the bulk of the TypeScript output is pinned by the golden files.</summary>
[TestClass]
public sealed class TypeScriptEarlyBoundModuleTests
{
    private static void AssertContains(string content, string expected) =>
        StringAssert.Contains(content, expected, StringComparison.Ordinal);

    private static void AssertLacks(string content, string unexpected) =>
        Assert.IsFalse(content.Contains(unexpected, StringComparison.Ordinal), $"Unexpected \"{unexpected}\" in:\n{content}");

    private static Dictionary<string, string> Generate(MetadataSnapshot snapshot, int language = 1033) =>
        new TypeScriptEarlyBoundModule(language, "out")
            .Generate(new GenerationModel(null) { Metadata = snapshot })
            .ToDictionary(file => file.Path["out/".Length..], file => file.Content);

    private static FormControlMetadata Bound(string column) => new() { Id = column, Column = column };

    private static FormControlMetadata Unbound(string id, FormControlKind kind) => new() { Id = id, Kind = kind };

    private static FormMetadata Form(string name, FormType type, params FormControlMetadata[] controls) => new()
    {
        Id = "00000000-0000-0000-0000-000000000001",
        Name = name,
        Type = type,
        Tabs = [new FormTabMetadata { Name = "general", Sections = [new FormSectionMetadata { Name = "main", Controls = controls }] }],
    };

    [TestMethod]
    public void Generate_WithoutSnapshot_ProducesNothing()
    {
        var module = new TypeScriptEarlyBoundModule(1033, "out");

        Assert.AreEqual("out", module.OutputDirectory);
        Assert.IsEmpty(module.Generate(new GenerationModel(null)).ToArray());
    }

    [TestMethod]
    public void Generate_MinimalTable_HasNoOptionalSections()
    {
        var files = Generate(Snapshots.Of(Snapshots.Table("thing")));

        CollectionAssert.AreEqual(new[] { "tables/Thing.ts", "index.ts" }, files.Keys.ToArray());
        Assert.AreEqual(
            GeneratedHeader.Text +
            "// Re-exports every generated module.\n" +
            "export * from \"./tables/Thing.ts\";\n",
            files["index.ts"]);
        Assert.AreEqual(
            GeneratedHeader.Text +
            "\n" +
            "/** thing (table thing). */\n" +
            "export const Thing = {\n" +
            "  /** The logical name of the table. */\n" +
            "  EntityLogicalName: \"thing\",\n" +
            "  /** The entity set name of the table in the Web API. */\n" +
            "  EntitySetName: \"things\",\n" +
            "  /** The logical name of the primary key column. */\n" +
            "  PrimaryIdAttribute: \"thingid\",\n" +
            "  /** Logical names of the columns. */\n" +
            "  Fields: {\n" +
            "    /** thingid (uniqueIdentifier). */\n" +
            "    Thingid: \"thingid\",\n" +
            "  },\n" +
            "} as const;\n" +
            "\n" +
            "/** Form attribute types of the columns of thing, by logical name. */\n" +
            "export interface ThingAttributes {\n" +
            "  readonly thingid: Xrm.Attributes.Attribute;\n" +
            "}\n" +
            "\n" +
            "/**\n" +
            " * A row of thing as the Web API returns it. Only selected columns are present; lookups\n" +
            " * appear as _<column>_value with the id of the referenced row, multi-select choices as \"1,2\".\n" +
            " */\n" +
            "export interface ThingRow {\n" +
            "  /** thingid */\n" +
            "  readonly thingid?: string;\n" +
            "}\n",
            files["tables/Thing.ts"]);
    }

    [TestMethod]
    public void Generate_EveryColumnType_MapsToItsAttributeControlAndJsonType()
    {
        var types = Enum.GetValues<AttributeType>();
        var attributes = types.Select(type => Snapshots.Attribute("c_" + type.ToString().ToLowerInvariant(), type) with
        {
            Targets = AttributeKindsOf(type) ? ["other"] : null,
            Options = IsChoice(type) ? [Snapshots.Option(1, "One")] : null,
        }).ToArray();
        var table = Snapshots.Table("thing", attributes) with
        {
            Forms = [Form("Everything", FormType.Main, [.. attributes.Select(attribute => Bound(attribute.LogicalName))])],
        };

        var files = Generate(Snapshots.Of(table));
        var row = files["tables/Thing.ts"];
        var form = files["forms/ThingEverythingMainForm.ts"];

        string[] expected =
        [
            "Text|Xrm.Attributes.StringAttribute|Xrm.Controls.StringControl|string",
            "Memo|Xrm.Attributes.StringAttribute|Xrm.Controls.StringControl|string",
            "WholeNumber|Xrm.Attributes.NumberAttribute|Xrm.Controls.NumberControl|number",
            "BigInt|Xrm.Attributes.NumberAttribute|Xrm.Controls.NumberControl|number",
            "DecimalNumber|Xrm.Attributes.NumberAttribute|Xrm.Controls.NumberControl|number",
            "FloatingPoint|Xrm.Attributes.NumberAttribute|Xrm.Controls.NumberControl|number",
            "Money|Xrm.Attributes.NumberAttribute|Xrm.Controls.NumberControl|number",
            "Boolean|Xrm.Attributes.BooleanAttribute|Xrm.Controls.BooleanControl|boolean",
            "DateTime|Xrm.Attributes.DateAttribute|Xrm.Controls.DateControl|string",
            "Lookup|Xrm.Attributes.LookupAttribute|Xrm.Controls.LookupControl|string",
            "Customer|Xrm.Attributes.LookupAttribute|Xrm.Controls.LookupControl|string",
            "Owner|Xrm.Attributes.LookupAttribute|Xrm.Controls.LookupControl|string",
            "Picklist|Xrm.Attributes.OptionSetAttribute<Thing_C_picklist>|Xrm.Controls.OptionSetControl|Thing_C_picklist",
            "State|Xrm.Attributes.OptionSetAttribute<Thing_C_state>|Xrm.Controls.OptionSetControl|Thing_C_state",
            "Status|Xrm.Attributes.OptionSetAttribute<Thing_C_status>|Xrm.Controls.OptionSetControl|Thing_C_status",
            "MultiSelect|Xrm.Attributes.MultiSelectOptionSetAttribute<Thing_C_multiselect>|Xrm.Controls.MultiSelectOptionSetControl|string",
            "UniqueIdentifier|Xrm.Attributes.Attribute|Xrm.Controls.StandardControl|string",
            "Image|Xrm.Attributes.Attribute|Xrm.Controls.StandardControl|string",
            "File|Xrm.Attributes.Attribute|Xrm.Controls.StandardControl|string",
        ];
        Assert.HasCount(types.Length, expected);
        foreach (var line in expected.Select(entry => entry.Split('|')))
        {
            var column = "c_" + line[0].ToLowerInvariant();
            var property = AttributeKindsOf(Enum.Parse<AttributeType>(line[0])) ? $"_{column}_value" : column;
            AssertContains(row, $"  readonly {column}: {line[1]};\n");
            AssertContains(row, $"  readonly {property}?: {line[3]} | null;\n");
            AssertContains(form, $"  readonly {column}: {line[2]};\n");
        }

        AssertContains(form, "  readonly lookups: \"c_customer\" | \"c_lookup\" | \"c_owner\";\n");
    }

    [TestMethod]
    public void Generate_UnboundControls_MapToTheirControlTypes()
    {
        var table = Snapshots.Table("thing") with
        {
            Forms =
            [
                Form(
                    "Thing",
                    FormType.Main,
                    Unbound("Grid", FormControlKind.Subgrid),
                    Unbound("Web", FormControlKind.WebResource),
                    Unbound("Frame", FormControlKind.Iframe),
                    Unbound("Quick", FormControlKind.QuickView),
                    Unbound("1st", FormControlKind.Other)),
            ],
        };

        var form = Generate(Snapshots.Of(table))["forms/ThingMainForm.ts"];

        AssertContains(form, "  readonly Grid: Xrm.Controls.GridControl;\n");
        AssertContains(form, "  readonly Web: Xrm.Controls.FramedControl;\n");
        AssertContains(form, "  readonly Frame: Xrm.Controls.IframeControl;\n");
        AssertContains(form, "  readonly Quick: Xrm.Controls.QuickFormControl;\n");
        AssertContains(form, "  readonly \"1st\": Xrm.Controls.Control;\n");
        AssertContains(form, "    _1st: \"1st\",\n");
        AssertContains(form, "  readonly attributes: never;\n");
        AssertContains(form, "  readonly lookups: never;\n");
        AssertContains(form, "  readonly subgrids: \"Grid\";\n");
        AssertContains(form, "  readonly tabs: \"general\";\n");
        AssertContains(form, "    General: \"general\",\n");
        AssertContains(form, "    Main: \"main\",\n");
    }

    [TestMethod]
    public void Generate_ControlNamesThatCollide_GetASuffix()
    {
        var table = Snapshots.Table("thing", Snapshots.Attribute("a_b", AttributeType.Text, "A_b")) with
        {
            Forms = [Form("Thing", FormType.Main, Bound("a_b"), Unbound("a-b", FormControlKind.Other))],
        };

        var form = Generate(Snapshots.Of(table))["forms/ThingMainForm.ts"];

        AssertContains(form, "    A_b: \"a_b\",\n    A_b_2: \"a-b\",\n");
    }

    [TestMethod]
    [DataRow("Account", FormType.Main, "AccountMainForm")]
    [DataRow(" Account ", FormType.Main, "AccountMainForm")]
    [DataRow("Account Quick Create", FormType.QuickCreate, "AccountQuickCreateForm")]
    [DataRow("Quick Create", FormType.QuickCreate, "AccountQuickCreateForm")]
    [DataRow("Account", FormType.QuickCreate, "AccountQuickCreateForm")]
    [DataRow("Sales Insights", FormType.Main, "AccountSalesInsightsMainForm")]
    [DataRow("Main Info", FormType.Main, "AccountMainInfoMainForm")]
    [DataRow("Main", FormType.Main, "AccountMainForm")]
    [DataRow("Main", FormType.QuickCreate, "AccountMainQuickCreateForm")]
    [DataRow("account details", FormType.Main, "AccountDetailsMainForm")]
    [DataRow("Accounting", FormType.Main, "AccountAccountingMainForm")]
    [DataRow("Übersicht", FormType.Main, "AccountÜbersichtMainForm")]
    [DataRow("", FormType.Main, "AccountMainForm")]
    public void FormName_CombinesTableNameAndType(string name, FormType type, string expected)
    {
        var form = new FormMetadata { Id = "x", Name = name, Type = type, Tabs = [] };

        Assert.AreEqual(expected, TypeScriptPlanBuilder.FormName("Account", form));
    }

    [TestMethod]
    public void Generate_NameClashes_AreResolvedTableByTable()
    {
        var thing = Snapshots.Table("thing") with
        {
            Forms = [Form("Thing", FormType.Main), Form("Thing", FormType.Main) with { Id = "00000000-0000-0000-0000-000000000002" }],
        };
        var row = Snapshots.Table("thingrow") with { SchemaName = "ThingRow" };

        var files = Generate(Snapshots.Of(thing, row));

        CollectionAssert.AreEqual(
            new[] { "forms/ThingMainForm.ts", "forms/ThingMainForm_2.ts", "tables/Thing.ts", "tables/ThingRow.ts", "index.ts" },
            files.Keys.ToArray());
        AssertContains(files["tables/Thing.ts"], "export interface ThingRow_2 {\n");
        AssertContains(files["tables/ThingRow.ts"], "export interface ThingRowRow {\n");
        AssertContains(files["forms/ThingMainForm_2.ts"], "export interface ThingMainForm_2Controls {\n");
        AssertContains(files["forms/ThingMainForm_2.ts"], "export interface ThingMainForm_2Context extends");
        AssertContains(files["forms/ThingMainForm_2.ts"], "getAttribute<TName extends ThingMainForm_2[\"attributes\"]>(name: TName): ThingAttributes[TName] | null;");
        AssertContains(files["forms/ThingMainForm_2.ts"], "import type { ThingAttributes } from \"../tables/Thing.ts\";");
    }

    [TestMethod]
    public void Generate_Relationships_UseTheirNavigationPropertyOrADefault()
    {
        var table = Snapshots.Table("thing", Snapshots.Attribute("parentid", AttributeType.Lookup) with { Targets = ["thing"] }) with
        {
            FormatVersion = 2,
            ManyToOne =
            [
                new ManyToOneMetadata { SchemaName = "thing_parent", ReferencedTable = "thing", ReferencingAttribute = "parentid" },
                new ManyToOneMetadata { SchemaName = "thing_other", ReferencedTable = "thing", ReferencingAttribute = "parentid", NavigationProperty = "parentid_thing" },
            ],
            OneToMany = [new OneToManyMetadata { SchemaName = "thing_parent", ReferencingTable = "thing", ReferencingAttribute = "parentid", NavigationProperty = "children" }],
            ManyToMany = [new ManyToManyMetadata { SchemaName = "thing_peer", IntersectTable = "thing_peers", OtherTable = "thing", NavigationProperty = "peers" }],
        };

        var content = Generate(Snapshots.Of(table))["tables/Thing.ts"];

        AssertContains(
            content,
            "  NavigationProperties: {\n" +
            "    /** Many-to-one: parentid references thing. */\n" +
            "    Thing_other: \"parentid_thing\",\n" +
            "    /** Many-to-one: parentid references thing. */\n" +
            "    Thing_parent: \"parentid\",\n" +
            "    /** One-to-many: rows of thing reference this table through parentid. */\n" +
            "    Thing_parent_2: \"children\",\n" +
            "    /** Many-to-many with thing through thing_peers. */\n" +
            "    Thing_peer: \"peers\",\n" +
            "  },\n" +
            "} as const;\n");
    }

    [TestMethod]
    public void Generate_ColumnsSharingAGlobalChoice_ImportItOnce()
    {
        var choice = new OptionSetMetadata { Name = "size", DisplayName = Snapshots.Labels(), Options = [Snapshots.Option(1, "Small")] };
        var table = Snapshots.Table(
            "thing",
            Snapshots.Attribute("a", AttributeType.Picklist) with { OptionSet = "size" },
            Snapshots.Attribute("b", AttributeType.MultiSelect) with { OptionSet = "size" });

        var files = Generate(new MetadataSnapshot("metadata", [table], [choice], []));

        Assert.AreEqual(1, files["tables/Thing.ts"].Split("import type").Length - 1);
        AssertContains(files["tables/Thing.ts"], "import type { Size } from \"../optionsets/Size.ts\";\n\n");
        AssertContains(files["optionsets/Size.ts"], "/** size (global choice size). */\n");
    }

    [TestMethod]
    public void Generate_ColumnsThatCannotBeRead_AreNotInTheRow()
    {
        var table = Snapshots.Table("thing", Snapshots.Attribute("secret", AttributeType.Text) with { IsValidForRead = false });

        var content = Generate(Snapshots.Of(table))["tables/Thing.ts"];

        AssertContains(content, "  readonly secret: Xrm.Attributes.StringAttribute;\n");
        AssertLacks(content, "readonly secret?");
    }

    [TestMethod]
    public void Generate_Labels_UseTheConfiguredLanguageAndAreSafeInComments()
    {
        var table = Snapshots.Table("thing", Snapshots.Attribute("size", AttributeType.Picklist) with
        {
            DisplayName = Snapshots.Labels((1031, "Größe"), (1033, "Size */ end\nnext")),
            Options = [Snapshots.Option(2), Snapshots.Option(1, "Small */")],
        });

        var german = Generate(Snapshots.Of(table), 1031);
        var english = Generate(Snapshots.Of(table));

        AssertContains(german["tables/Thing.ts"], "    /** Größe (picklist). */\n    Size: \"size\",\n");
        AssertContains(english["tables/Thing.ts"], "    /** Size *\\/ end next (picklist). */\n");
        Assert.AreEqual(
            GeneratedHeader.Text +
            "/** Options of the column size of the table thing. */\n" +
            "export const Thing_Size = {\n" +
            "  /** Small *\\/ */\n" +
            "  Small: 1,\n" +
            "  /** Value2 */\n" +
            "  Value2: 2,\n" +
            "} as const;\n" +
            "\n" +
            "/** A value of Thing_Size. */\n" +
            "export type Thing_Size = (typeof Thing_Size)[keyof typeof Thing_Size];\n",
            english["optionsets/Thing_Size.ts"]);
        AssertContains(english["tables/Thing.ts"], "import type { Thing_Size } from \"../optionsets/Thing_Size.ts\";\n\n/** thing (table thing). */\n");
    }

    [TestMethod]
    public void Generate_TableWithoutDisplayName_IsDescribedByItsSchemaName()
    {
        var table = Snapshots.Table("thing", Snapshots.Attribute("size", AttributeType.Text, "Size")) with { SchemaName = "Thing_Schema" };

        var content = Generate(Snapshots.Of(table))["tables/Thing_Schema.ts"];

        AssertContains(content, "/** Thing_Schema (table thing). */\n");
        AssertContains(content, "    /** Size (string). */\n");
        AssertContains(content, "  /** Size */\n  readonly size?: string | null;\n");
    }

    private static bool AttributeKindsOf(AttributeType type) => D365Tools.Generators.Metadata.Rules.AttributeKinds.IsLookup(type);

    private static bool IsChoice(AttributeType type) => D365Tools.Generators.Metadata.Rules.AttributeKinds.IsChoice(type);
}
