// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using D365Tools.Mcp.Customizing;
using D365Tools.Mcp.Tests.TestSupport;
using D365Tools.Mcp.Tools;
using D365Tools.Runtime.Errors;
using D365Tools.Solutions.Customizing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Mcp.Tests.Customizing;

[TestClass]
public sealed class FormArgumentsTests
{
    private const string View = "00000000-0000-0000-0000-0000000000a2";

    private static readonly JsonSerializerOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly FormInputs Inputs = new(
        "account",
        new Dictionary<string, FormColumn>(StringComparer.OrdinalIgnoreCase)
        {
            ["name"] = new("name", "String", "Text", true, true, new Dictionary<int, string> { [1033] = "Account Name" }),
            ["secret"] = new("secret", "Virtual", null, false, false, new Dictionary<int, string>()),
        },
        [1031, 1033],
        1033);

    [TestMethod]
    public void EveryField_OfEveryOperation_IsRead()
    {
        var operations = Read(
            """{"op":"addField","column":"Name","label":{"1031":"Name DE","1033":"Name EN"},"at":{"section":"main","column":2,"row":3}}""",
            """{"op":"addField","column":"name","after":"x"}""",
            """{"op":"addSubgrid","id":"g","table":"contact","view":"VIEW","relationship":"rel","recordsPerPage":250,"label":"Grid","before":"x"}""",
            """{"op":"addSubgrid","id":"g2","table":"contact","view":"VIEW","recordsPerPage":1,"at":{"section":"s"}}""",
            """{"op":"addSubgrid","id":"g3","table":"contact","view":"VIEW"}""",
            """{"op":"addSpacer","at":{"section":"s","column":1}}""",
            """{"op":"moveControl","control":"c","before":"d"}""",
            """{"op":"removeControl","control":"c","allowRequired":true}""",
            """{"op":"removeControl","control":"c"}""",
            """{"op":"setControl","control":"c","label":"L","showLabel":false,"visible":false,"readOnly":true,"colSpan":2,"rowSpan":3}""",
            """{"op":"setControl","control":"c","showLabel":true,"visible":true,"readOnly":false}""",
            """{"op":"addSection","name":"s","tab":"t","label":"S","columns":3,"tabColumn":2,"before":"b","showLabel":false}""",
            """{"op":"addSection","name":"s2","tab":"t","after":"a"}""",
            """{"op":"updateSection","section":"s","label":"S","showLabel":false,"visible":false,"columns":2}""",
            """{"op":"moveSection","section":"s","tab":"t","tabColumn":2,"after":"a"}""",
            """{"op":"moveSection","section":"s","before":"b"}""",
            """{"op":"removeSection","section":"s","allowRequired":true}""",
            """{"op":"removeSection","section":"s"}""",
            """{"op":"addTab","name":"t","label":"T","widths":[30,70],"before":"b"}""",
            """{"op":"addTab","name":"t2","after":"a"}""",
            """{"op":"updateTab","tab":"t","label":"T","visible":false,"expanded":false,"showLabel":false}""",
            """{"op":"moveTab","tab":"t","before":"b"}""",
            """{"op":"moveTab","tab":"t","after":"a"}""",
            """{"op":"removeTab","tab":"t","allowRequired":true}""",
            """{"op":"removeTab","tab":"t"}""");

        CollectionAssert.AreEqual(Expected.Operations.ReplaceLineEndings("\n").Split('\n'), operations.Operations.Select(Describe).ToArray());
        Assert.AreEqual(3, operations.Views.Count);
        Assert.AreEqual(new FormSubgridView("contact", Guid.Parse(View)), operations.Views[0]);
    }

    [TestMethod]
    [DataRow("""{"op":"addSubgrid","id":"g","table":"contact","view":"VIEW","recordsPerPage":251}""", "operations[0].recordsPerPage")]
    [DataRow("""{"op":"addSubgrid","id":"g","table":"contact","view":"VIEW","recordsPerPage":0}""", "operations[0].recordsPerPage")]
    [DataRow("""{"op":"addSubgrid","id":"g","table":"contact","view":"nope"}""", "operations[0].view")]
    [DataRow("""{"op":"addSpacer","before":"a","after":"b"}""", "operations[0].at")]
    [DataRow("""{"op":"addSpacer","before":"a","at":{"section":"s"}}""", "operations[0].at")]
    [DataRow("""{"op":"addSpacer","at":"s"}""", "operations[0].at")]
    [DataRow("""{"op":"addSpacer","at":{"section":"s","row":"1"}}""", "operations[0].at.row")]
    [DataRow("""{"op":"addTab","name":"t","widths":[50,"x"]}""", "operations[0].widths")]
    [DataRow("""{"op":"addTab","name":"t","widths":50}""", "operations[0].widths")]
    [DataRow("""{"op":"addTab","name":"t","label":{}}""", "operations[0].label")]
    [DataRow("""{"op":"addTab","name":"t","label":{"1033":" "}}""", "operations[0].label")]
    [DataRow("""{"op":"addTab","name":"t","label":{"1033":1}}""", "operations[0].label")]
    [DataRow("""{"op":"addTab","name":"t","label":{"en":"T"}}""", "operations[0].label")]
    [DataRow("""{"op":"addTab","name":"t","label":true}""", "operations[0].label")]
    [DataRow("""{"op":"updateTab","tab":"t","visible":"no"}""", "operations[0].visible")]
    [DataRow("""{"op":"updateSection","section":"s","columns":1.5}""", "operations[0].columns")]
    [DataRow("""{"op":"moveTab","tab":" "}""", "operations[0].tab")]
    [DataRow("""{"op":"moveTab","tab":3}""", "operations[0].tab")]
    [DataRow("""{"op":"rename"}""", "operations[0].op")]
    public void Malformed_Fields_AreNamed(string operation, string argument)
    {
        var error = Assert.ThrowsExactly<D365Exception>(() => Read(operation));

        Assert.AreEqual("mcp.tool.argumentInvalid", error.Error.ErrorCode);
        Assert.AreEqual(argument, Arg(error, "argument"));
    }

    [TestMethod]
    public void Missing_Fields_AndOperations_AreNamed()
    {
        var error = Assert.ThrowsExactly<D365Exception>(() => Read("{}", """{"op":"moveTab"}"""));
        Assert.AreEqual(("mcp.tool.argumentMissing", "operations[0].op"), (error.Error.ErrorCode, Arg(error, "argument")));

        error = Assert.ThrowsExactly<D365Exception>(() => Read("""{"op":"addSpacer","at":{"column":1}}"""));
        Assert.AreEqual(("mcp.tool.argumentMissing", "operations[0].at.section"), (error.Error.ErrorCode, Arg(error, "argument")));

        error = Assert.ThrowsExactly<D365Exception>(() => FormArguments.Read(new ToolArguments(Fixtures.Args("""{"operations":[]}""")), Inputs));
        Assert.AreEqual(("mcp.tool.argumentMissing", "operations"), (error.Error.ErrorCode, Arg(error, "argument")));
    }

    [TestMethod]
    public void Columns_AndLanguages_AreChecked()
    {
        var error = Assert.ThrowsExactly<D365Exception>(() => Read("""{"op":"addField","column":"nope"}"""));
        Assert.AreEqual(("customizing.form.columnUnknown", "account", "nope"), (error.Error.ErrorCode, Arg(error, "table"), Arg(error, "column")));

        error = Assert.ThrowsExactly<D365Exception>(() => Read("""{"op":"addField","column":"secret"}"""));
        Assert.AreEqual(("customizing.form.columnNotForForm", "secret", "Virtual"), (error.Error.ErrorCode, Arg(error, "column"), Arg(error, "type")));

        error = Assert.ThrowsExactly<D365Exception>(() => Read("""{"op":"addTab","name":"t","label":{"1036":"T"}}"""));
        Assert.AreEqual(("mcp.customizing.languageNotProvisioned", "1036", "1031, 1033"), (error.Error.ErrorCode, Arg(error, "language"), Arg(error, "languages")));
    }

    [TestMethod]
    public void NamesLanguages_OnlyForLabelObjects()
    {
        Assert.IsTrue(FormArguments.NamesLanguages(new ToolArguments(Fixtures.Args("""{"operations":[{"op":"addTab","label":"T"},{"op":"addTab","label":{"1033":"T"}}]}"""))));
        Assert.IsFalse(FormArguments.NamesLanguages(new ToolArguments(Fixtures.Args("""{"operations":[{"op":"addTab","label":"T"},{"op":"addTab"}]}"""))));
    }

    private static (IReadOnlyList<FormOperation> Operations, IReadOnlyList<FormSubgridView> Views) Read(params string[] operations) =>
        FormArguments.Read(new ToolArguments(Fixtures.Args("{\"operations\":[" + string.Join(",", operations).Replace("VIEW", View, StringComparison.Ordinal) + "]}")), Inputs);

    private static string Describe(FormOperation operation) => operation.GetType().Name + " " + JsonSerializer.Serialize(operation, operation.GetType(), Options);

    private static string? Arg(D365Exception error, string name) => error.Error.Arguments.TryGetValue(name, out var value) ? value?.ToString() : null;

    private static class Expected
    {
        public const string Operations =
            """
            AddFieldOperation {"Column":"name","ClassId":"{4273EDBD-AC1D-40D3-9FB2-095C621B552D}","Texts":{"1031":"Name DE","1033":"Name EN"},"Placement":{"Before":null,"After":null,"Section":"main","Column":2,"Row":3},"Name":"addField"}
            AddFieldOperation {"Column":"name","ClassId":"{4273EDBD-AC1D-40D3-9FB2-095C621B552D}","Texts":{"1033":"Account Name"},"Placement":{"Before":null,"After":"x","Section":null,"Column":null,"Row":null},"Name":"addField"}
            AddSubgridOperation {"Id":"g","Table":"contact","View":"00000000-0000-0000-0000-0000000000a2","Relationship":"rel","RecordsPerPage":250,"Texts":{"1033":"Grid"},"Placement":{"Before":"x","After":null,"Section":null,"Column":null,"Row":null},"Name":"addSubgrid"}
            AddSubgridOperation {"Id":"g2","Table":"contact","View":"00000000-0000-0000-0000-0000000000a2","Relationship":null,"RecordsPerPage":1,"Texts":{"1033":"g2"},"Placement":{"Before":null,"After":null,"Section":"s","Column":null,"Row":null},"Name":"addSubgrid"}
            AddSubgridOperation {"Id":"g3","Table":"contact","View":"00000000-0000-0000-0000-0000000000a2","Relationship":null,"RecordsPerPage":4,"Texts":{"1033":"g3"},"Placement":{"Before":null,"After":null,"Section":null,"Column":null,"Row":null},"Name":"addSubgrid"}
            AddSpacerOperation {"Placement":{"Before":null,"After":null,"Section":"s","Column":1,"Row":null},"Name":"addSpacer"}
            MoveControlOperation {"Control":"c","Placement":{"Before":"d","After":null,"Section":null,"Column":null,"Row":null},"Name":"moveControl"}
            RemoveControlOperation {"Control":"c","AllowRequired":true,"Name":"removeControl"}
            RemoveControlOperation {"Control":"c","AllowRequired":false,"Name":"removeControl"}
            SetControlOperation {"Control":"c","Texts":{"1033":"L"},"ShowLabel":false,"Visible":false,"Disabled":true,"ColSpan":2,"RowSpan":3,"Name":"setControl"}
            SetControlOperation {"Control":"c","Texts":null,"ShowLabel":true,"Visible":true,"Disabled":false,"ColSpan":null,"RowSpan":null,"Name":"setControl"}
            AddSectionOperation {"Section":"s","Tab":"t","Texts":{"1033":"S"},"Columns":3,"TabColumn":2,"Before":"b","After":null,"ShowLabel":false,"Name":"addSection"}
            AddSectionOperation {"Section":"s2","Tab":"t","Texts":{"1033":"s2"},"Columns":1,"TabColumn":null,"Before":null,"After":"a","ShowLabel":true,"Name":"addSection"}
            UpdateSectionOperation {"Section":"s","Texts":{"1033":"S"},"ShowLabel":false,"Visible":false,"Columns":2,"Name":"updateSection"}
            MoveSectionOperation {"Section":"s","Tab":"t","TabColumn":2,"Before":null,"After":"a","Name":"moveSection"}
            MoveSectionOperation {"Section":"s","Tab":null,"TabColumn":null,"Before":"b","After":null,"Name":"moveSection"}
            RemoveSectionOperation {"Section":"s","AllowRequired":true,"Name":"removeSection"}
            RemoveSectionOperation {"Section":"s","AllowRequired":false,"Name":"removeSection"}
            AddTabOperation {"Tab":"t","Texts":{"1033":"T"},"Widths":[30,70],"Before":"b","After":null,"Name":"addTab"}
            AddTabOperation {"Tab":"t2","Texts":{"1033":"t2"},"Widths":[100],"Before":null,"After":"a","Name":"addTab"}
            UpdateTabOperation {"Tab":"t","Texts":{"1033":"T"},"Visible":false,"Expanded":false,"ShowLabel":false,"Name":"updateTab"}
            MoveTabOperation {"Tab":"t","Before":"b","After":null,"Name":"moveTab"}
            MoveTabOperation {"Tab":"t","Before":null,"After":"a","Name":"moveTab"}
            RemoveTabOperation {"Tab":"t","AllowRequired":true,"Name":"removeTab"}
            RemoveTabOperation {"Tab":"t","AllowRequired":false,"Name":"removeTab"}
            """;
    }
}
