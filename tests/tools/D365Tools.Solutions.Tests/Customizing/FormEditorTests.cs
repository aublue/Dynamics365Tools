// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Solutions.Customizing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Solutions.Tests.Customizing;

[TestClass]
public sealed class FormEditorTests
{
    internal const string Form =
        """
        <form>
          <tabs>
            <tab name="general" id="{11111111-0000-0000-0000-000000000001}" IsUserDefined="1">
              <labels><label description="General" languagecode="1033" /></labels>
              <columns>
                <column width="50%">
                  <sections>
                    <section name="main" id="{22222222-0000-0000-0000-000000000001}" columns="2">
                      <labels><label description="Main" languagecode="1033" /></labels>
                      <rows>
                        <row><cell id="{c0000000-0000-0000-0000-000000000001}"><control id="name" classid="{4273EDBD-AC1D-40D3-9FB2-095C621B552D}" datafieldname="name" /></cell><cell id="{c0000000-0000-0000-0000-000000000002}"><control id="code" classid="{4273EDBD-AC1D-40D3-9FB2-095C621B552D}" datafieldname="code" /></cell></row>
                        <row><cell id="{c0000000-0000-0000-0000-000000000003}"><control id="rate" classid="{C3EFE0C3-0EC6-42BE-8349-CBD9079DFD8E}" datafieldname="rate" /></cell><cell id="{c0000000-0000-0000-0000-000000000004}"><control id="score" classid="{0D2C745A-E5A8-4C8F-BA63-C6D3BB604660}" datafieldname="score" /></cell></row>
                        <row><cell id="{c0000000-0000-0000-0000-000000000005}" visible="false"><control id="flag" classid="{67FAC785-CD58-4F9F-ABB3-4B7DDC6ED5ED}" datafieldname="flag" /></cell><cell id="{c0000000-0000-0000-0000-000000000006}"><control id="count" classid="{C6D124CA-7EDA-4A60-AEA9-7FB8D318B68F}" datafieldname="count" /></cell></row>
                      </rows>
                    </section>
                  </sections>
                </column>
                <column width="50%">
                  <sections>
                    <section name="side" id="{22222222-0000-0000-0000-000000000002}" columns="1">
                      <labels><label description="Side" languagecode="1033" /></labels>
                      <rows>
                        <row><cell id="{c0000000-0000-0000-0000-000000000007}"><control id="ownerid" classid="{270BD3DB-D9AF-4782-9025-509E298DEC0A}" datafieldname="ownerid" /></cell></row>
                        <row><cell id="{c0000000-0000-0000-0000-000000000008}"><control id="notes" classid="{E0DECE4B-6FC8-4A8F-A065-082708572369}" datafieldname="notes" /></cell></row>
                      </rows>
                    </section>
                  </sections>
                </column>
              </columns>
            </tab>
            <tab name="details" id="{11111111-0000-0000-0000-000000000002}" IsUserDefined="1">
              <labels><label description="Details" languagecode="1033" /><label description="Details DE" languagecode="1031" /></labels>
              <columns>
                <column width="100%">
                  <sections>
                    <section name="grid" id="{22222222-0000-0000-0000-000000000003}" columns="3">
                      <labels><label description="Grid" languagecode="1033" /></labels>
                      <rows>
                        <row><cell id="{c0000000-0000-0000-0000-000000000009}" colspan="2"><control id="color" classid="{3EF39988-22BB-4F0B-BBBE-64B5A3748AEE}" datafieldname="color" /></cell><cell id="{c0000000-0000-0000-0000-00000000000a}"><control id="due" classid="{5B773807-9FB2-42DB-97C3-7A91EFF8ADFF}" datafieldname="due" /></cell></row>
                        <row><cell id="{c0000000-0000-0000-0000-00000000000b}" visible="false"><control id="tags" classid="{4AA28AB7-9C13-4F57-A73D-AD894D048B5F}" datafieldname="tags" /></cell><cell id="{c0000000-0000-0000-0000-00000000000c}"><control id="amount" classid="{533B9E00-756B-4312-95A0-DC888637AC78}" datafieldname="amount" /></cell><cell id="{c0000000-0000-0000-0000-00000000000d}"><control id="website" classid="{71716B6C-711E-476C-8AB8-5D11542BFB47}" datafieldname="website" /></cell></row>
                      </rows>
                    </section>
                    <section name="extra" id="{22222222-0000-0000-0000-000000000004}" columns="1">
                      <labels><label description="Extra" languagecode="1033" /></labels>
                      <rows><row><cell id="{c0000000-0000-0000-0000-00000000000e}"><control id="createdon" classid="{5B773807-9FB2-42DB-97C3-7A91EFF8ADFF}" datafieldname="createdon" /></cell></row></rows>
                    </section>
                  </sections>
                </column>
              </columns>
            </tab>
          </tabs>
          <header id="{33333333-0000-0000-0000-000000000001}" columns="111">
            <rows><row><cell id="{c0000000-0000-0000-0000-00000000000f}"><control id="header_size" classid="{3EF39988-22BB-4F0B-BBBE-64B5A3748AEE}" datafieldname="size" /></cell><cell id="{c0000000-0000-0000-0000-000000000010}"><control id="header_ownerid" classid="{270BD3DB-D9AF-4782-9025-509E298DEC0A}" datafieldname="ownerid" /></cell></row></rows>
          </header>
          <events><event name="onload" application="false" active="false"><Handlers /></event></events>
        </form>
        """;

    private static readonly Dictionary<int, string> Label = new() { [1033] = "New" };

    private static readonly ConcurrentDictionary<string, int> Calls = new(StringComparer.Ordinal);

    internal static FormEditOptions Options(params string[] required)
    {
        var next = 0;
        return new FormEditOptions(
            new HashSet<string>(required, StringComparer.OrdinalIgnoreCase),
            () => "{" + new Guid(0xeeeeeeee, 0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)++next).ToString() + "}");
    }

    private static (FormDocument Form, FormEditResult Result) Edit(FormOperation operation, [CallerMemberName] string test = "") => Edit([operation], test);

    private static (FormDocument Form, FormEditResult Result) Edit(FormOperation[] operations, [CallerMemberName] string test = "")
    {
        var form = FormDocument.Parse(Form);
        var result = FormEditor.Apply(form, operations, Options());
        Golden(form, test);
        return (FormDocument.Parse(form.Xml), result);
    }

    // The whole edited form is compared with a reviewed copy, so every attribute, filler and row of the change is pinned.
    internal static void Golden(FormDocument form, string test)
    {
        var name = test + "-" + Calls.AddOrUpdate(test, 1, (_, count) => count + 1).ToString(CultureInfo.InvariantCulture) + ".xml";
        if (Environment.GetEnvironmentVariable("D365T_UPDATE_GOLDEN") is { Length: > 0 } target)
        {
            Directory.CreateDirectory(Path.Combine(target, "edits"));
            File.WriteAllText(Path.Combine(target, "edits", name), form.Xml + "\n");
        }

        Assert.AreEqual(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "FormFixtures", "edits", name)).TrimEnd('\n'), form.Xml, name);
    }

    private static string Section(FormDocument form, string name) => FormLayoutTests.Describe(form.FindSection(name)!.Value.Section);

    private static AddFieldOperation Field(string column, FormPlacement placement) => new(column, FormControlClasses.Text, Label, placement);

    internal static string? Arg(D365Exception error, string name) => error.Error.Arguments.TryGetValue(name, out var value) ? value?.ToString() : null;

    private static void Throws(string key, Action action)
    {
        var error = Assert.ThrowsExactly<D365Exception>(action);
        Assert.AreEqual(key, error.ErrorCode);
    }

    [TestMethod]
    public void Original_RendersAsExpected()
    {
        var form = FormDocument.Parse(Form);

        Assert.AreEqual("main columns 2: name 1.1, rate 1.2, code 2.1, score 2.2, count 2.3", Section(form, "main"));
        Assert.AreEqual("grid table 3: color 1.1, due 3.1, amount 1.2, website 2.2", Section(form, "grid"));
    }

    [TestMethod]
    public void AddBefore_InColumnSection_PushesOnlyThatColumnDown()
    {
        var (form, result) = Edit(Field("extra1", new FormPlacement { Before = "score" }));

        Assert.AreEqual("main columns 2: name 1.1, rate 1.2, code 2.1, extra1 2.2, score 2.3, count 2.4", Section(form, "main"));
        Assert.AreEqual(new FormPosition("extra1", "general", "main", 2, 2), result.Placed.Single());
        CollectionAssert.AreEqual(new[] { "main" }, result.Sections.ToArray());
        var cell = form.FindControl("extra1")!.Cell;
        Assert.AreEqual("{eeeeeeee-0000-0000-0000-000000000001}", cell.Id);
        Assert.AreEqual("{eeeeeeee-0000-0000-0000-000000000002}", cell.Control!.UniqueId);
        Assert.AreEqual(("extra1", FormControlClasses.Text, false, "New"), (cell.Control.DataField, cell.Control.ClassId, cell.Control.Disabled, cell.Labels[1033]));
        Assert.IsTrue(form.FindControl("flag")!.Cell.Visible is false);
    }

    [TestMethod]
    public void AddAfter_InColumnSection_GoesRightBelowTheAnchor()
    {
        var (form, _) = Edit(Field("extra1", new FormPlacement { After = "rate" }));

        Assert.AreEqual("main columns 2: name 1.1, rate 1.2, extra1 1.3, code 2.1, score 2.2, count 2.3", Section(form, "main"));
    }

    [TestMethod]
    public void AddBefore_UsesAFreeSlotRightAbove()
    {
        var (form, _) = Edit([new RemoveControlOperation("rate", false), Field("extra1", new FormPlacement { Before = "name" }), Field("extra2", new FormPlacement { After = "name" })]);

        Assert.AreEqual("main columns 2: extra1 1.1, name 1.2, extra2 1.3, code 2.1, score 2.2, count 2.3", Section(form, "main"));
    }

    [TestMethod]
    public void AddBefore_InTableSection_InsertsARowAboveTheAnchor()
    {
        var (form, result) = Edit(Field("extra1", new FormPlacement { Before = "website" }));

        Assert.AreEqual("grid table 3: color 1.1, due 3.1, extra1 2.2, amount 1.3, website 2.3", Section(form, "grid"));
        Assert.AreEqual(new FormPosition("extra1", "details", "grid", 2, 2), result.Placed.Single());
        Assert.IsFalse(form.FindControl("tags")!.Cell.Visible);
    }

    [TestMethod]
    public void AddAfter_InTableSection_UsesTheBlankSlotBelow()
    {
        var (form, _) = Edit([Field("extra1", new FormPlacement { After = "due" }), Field("extra2", new FormPlacement { After = "amount" })]);

        Assert.AreEqual("grid table 3: color 1.1, due 3.1, amount 1.2, website 2.2, extra1 3.2, extra2 1.3", Section(form, "grid"));
    }

    [TestMethod]
    public void AddAfter_ARowSpanCell_GoesBelowItsLastRow()
    {
        var (form, _) = Edit([new SetControlOperation("count") { RowSpan = 2 }, Field("extra1", new FormPlacement { After = "count" })]);

        Assert.AreEqual("main columns 2: name 1.1, rate 1.2, code 2.1, score 2.2, count 2.3, extra1 2.4", Section(form, "main"));
        var placements = FormLayout.Resolve(form.FindSection("main")!.Value.Section).Placements;
        Assert.AreEqual(4, placements.Single(placement => placement.Cell.Name == "extra1").Row);
        Throws("customizing.form.slotOccupied", () => Edit(new SetControlOperation("rate") { RowSpan = 2 }));
    }

    [TestMethod]
    public void AddAtPosition_ColumnAndRowOfTheMap()
    {
        var (form, result) = Edit([
            Field("extra1", new FormPlacement { Section = "main", Column = 2, Row = 1 }),
            Field("extra2", new FormPlacement { Section = "main", Column = 1, Row = 3 }),
            Field("extra3", new FormPlacement { Section = "grid", Column = 3, Row = 2 }),
            Field("extra4", new FormPlacement { Section = "grid", Column = 2, Row = 1 }),
            Field("extra5", new FormPlacement { Section = "grid", Column = 1, Row = 4 })]);

        Assert.AreEqual("main columns 2: name 1.1, rate 1.2, extra2 1.3, extra1 2.1, code 2.2, score 2.3, count 2.4", Section(form, "main"));
        Assert.AreEqual("grid table 3: extra4 2.1, color 1.2, due 3.2, amount 1.3, website 2.3, extra3 3.3, extra5 1.4", Section(form, "grid"));
        CollectionAssert.AreEqual(new[] { "main 2.1", "main 1.3", "grid 3.3", "grid 2.1", "grid 1.4" }, result.Placed.Select(position => position.Section + " " + position.Column + "." + position.Row).ToArray());
    }

    [TestMethod]
    public void AddAtEnd_OfSectionOrOfAColumn()
    {
        var (form, _) = Edit([
            Field("extra1", new FormPlacement { Section = "main" }),
            Field("extra2", new FormPlacement { Section = "main" }),
            Field("extra3", new FormPlacement { Section = "main", Column = 2 }),
            Field("extra4", new FormPlacement { Section = "grid" }),
            Field("extra5", new FormPlacement { Section = "side" })]);

        Assert.AreEqual("main columns 2: name 1.1, rate 1.2, extra1 1.3, code 2.1, score 2.2, count 2.3, extra2 2.4, extra3 2.5", Section(form, "main"));
        Assert.AreEqual("grid table 3: color 1.1, due 3.1, amount 1.2, website 2.2, extra4 3.2", Section(form, "grid"));
        Assert.AreEqual("side columns 1: ownerid 1.1, notes 1.2, extra5 1.3", Section(form, "side"));
    }

    [TestMethod]
    public void AddAtPosition_OutsideTheSection_IsRefused()
    {
        Throws("customizing.form.positionInvalid", () => Edit(Field("x", new FormPlacement { Section = "main", Column = 3, Row = 1 })));
        Throws("customizing.form.positionInvalid", () => Edit(Field("x", new FormPlacement { Section = "main", Column = 0 })));
        Throws("customizing.form.positionInvalid", () => Edit(Field("x", new FormPlacement { Section = "main", Column = 1, Row = 0 })));
        Throws("customizing.form.positionInvalid", () => Edit(Field("x", new FormPlacement { Section = "main", Column = 1, Row = 4 })));
        Throws("customizing.form.positionInvalid", () => Edit(Field("x", new FormPlacement { Section = "grid", Column = 1, Row = 4 })));
        Throws("customizing.form.placementMissing", () => Edit(Field("x", new FormPlacement())));
        Throws("customizing.form.sectionUnknown", () => Edit(Field("x", new FormPlacement { Section = "nope" })));
        Throws("customizing.form.controlUnknown", () => Edit(Field("x", new FormPlacement { After = "nope" })));
    }

    [TestMethod]
    public void AddField_TwiceOnTheForm_GetsANumberedControlId()
    {
        var (form, result) = Edit([Field("name", new FormPlacement { Section = "side" }), Field("name", new FormPlacement { Section = "side" })]);

        CollectionAssert.AreEqual(new[] { "name1", "name2" }, result.Placed.Select(position => position.Control).ToArray());
        Assert.AreEqual("name", form.FindControl("name2")!.Cell.Control!.DataField);
    }

    [TestMethod]
    public void Move_WithinAColumnSection_ClosesTheGapAndOpensOne()
    {
        var (form, result) = Edit(new MoveControlOperation("name", new FormPlacement { After = "count" }));

        Assert.AreEqual("main columns 2: rate 1.1, code 2.1, score 2.2, count 2.3, name 2.4", Section(form, "main"));
        Assert.AreEqual(new FormPosition("name", "general", "main", 2, 4), result.Placed.Single());
        Assert.AreEqual("{c0000000-0000-0000-0000-000000000001}", form.FindControl("name")!.Cell.Id);
    }

    [TestMethod]
    public void Move_ToAnotherSection_AndOutOfATable()
    {
        var (form, _) = Edit([new MoveControlOperation("color", new FormPlacement { Before = "notes" }), new MoveControlOperation("website", new FormPlacement { Section = "extra" })]);

        Assert.AreEqual("side columns 1: ownerid 1.1, color 1.2, notes 1.3", Section(form, "side"));
        Assert.AreEqual("grid columns 3: amount 1.1, due 3.1", Section(form, "grid"));
        Assert.AreEqual("extra columns 1: createdon 1.1, website 1.2", Section(form, "extra"));
        Assert.AreEqual(1, form.FindControl("color")!.Cell.ColSpan);
        Assert.IsFalse(form.FindControl("tags")!.Cell.Visible);
    }

    [TestMethod]
    public void Move_ToItself_IsRefused()
    {
        Throws("customizing.form.placementMissing", () => Edit(new MoveControlOperation("name", new FormPlacement { Before = "name" })));
    }

    [TestMethod]
    public void Move_IntoAndOutOfTheHeader()
    {
        var (form, result) = Edit([
            new MoveControlOperation("header_size", new FormPlacement { After = "code" }),
            new MoveControlOperation("count", new FormPlacement { Before = "header_ownerid" }),
            new AddSpacerOperation(new FormPlacement { After = "header_ownerid" }),
            Field("extra1", new FormPlacement { Section = "header" })]);

        Assert.AreEqual("header columns 4: count 1.1, header_ownerid 2.1, spacer_1 3.1, extra1 4.1", FormLayoutTests.Describe(form.Header!));
        Assert.AreEqual("main columns 2: name 1.1, rate 1.2, code 2.1, header_size 2.2, score 2.3", Section(form, "main"));
        Assert.AreEqual(new FormPosition("count", null, "header", 1, 1), result.Placed[1]);
    }

    [TestMethod]
    public void Header_WithoutRows_GetsARow()
    {
        var form = FormDocument.Parse("<form><tabs /><header id=\"{33333333-0000-0000-0000-000000000001}\" /><footer /></form>");

        FormEditor.Apply(form, [Field("a", new FormPlacement { Section = "footer" }), Field("b", new FormPlacement { Section = "footer" })], Options());

        Assert.AreEqual("footer columns 2: a 1.1, b 2.1", FormLayoutTests.Describe(form.Footer!));
    }

    [TestMethod]
    public void Remove_InAColumnSection_MovesTheColumnUp()
    {
        var (form, result) = Edit(new RemoveControlOperation("code", false));

        Assert.AreEqual("main columns 2: name 1.1, rate 1.2, score 2.1, count 2.2", Section(form, "main"));
        Assert.AreEqual(0, result.Placed.Count);
        Assert.IsNull(form.FindControl("code"));
    }

    [TestMethod]
    public void Remove_InATableSection_DropsRowsThatBecomeBlank()
    {
        var form = FormLayoutTests.Probe("a");
        FormEditor.Apply(form, [new RemoveControlOperation("createdon", false), new RemoveControlOperation("modifiedon", false), new RemoveControlOperation("createdby", false)], Options());

        var section = form.FindSection("S3")!.Value.Section;
        Assert.AreEqual("S3 table 3: statuscode 1.1, modifiedby 3.1, dtm5_color 1.2, statecode 2.2", FormLayoutTests.Describe(section));
        Assert.AreEqual(2, section.Rows.Count);
    }

    [TestMethod]
    public void Remove_TheLastColumnSpan_TurnsTheTableIntoColumns_WithoutMovingCells()
    {
        var (form, _) = Edit([new RemoveControlOperation("color", false), new RemoveControlOperation("due", false)]);

        Assert.AreEqual("grid columns 3: amount 1.1, website 2.1", Section(form, "grid"));
        Assert.IsFalse(form.FindControl("tags")!.Cell.Visible);
    }

    [TestMethod]
    public void Remove_AHiddenCellOfATable()
    {
        var (form, _) = Edit(new RemoveControlOperation("tags", false));

        Assert.IsNull(form.FindControl("tags"));
        Assert.AreEqual("grid table 3: color 1.1, due 3.1, amount 1.2, website 2.2", Section(form, "grid"));
    }

    [TestMethod]
    public void Remove_TheLastControlOfARequiredColumn_NeedsAllowRequired()
    {
        var form = FormDocument.Parse(Form);
        var error = Assert.ThrowsExactly<D365Exception>(() => FormEditor.Apply(form, [new RemoveControlOperation("code", false)], Options("code", "ownerid")));
        Assert.AreEqual(("customizing.form.requiredRemoved", "code"), (error.ErrorCode, Arg(error, "column")));

        var allowed = FormEditor.Apply(FormDocument.Parse(Form), [new RemoveControlOperation("code", true)], Options("code", "ownerid"));
        CollectionAssert.AreEqual(new[] { "code" }, allowed.RemovedRequired.ToArray());

        // ownerid stays in the header, so its body control may go.
        var other = FormEditor.Apply(FormDocument.Parse(Form), [new RemoveControlOperation("ownerid", false)], Options("code", "ownerid"));
        Assert.AreEqual(0, other.RemovedRequired.Count);
    }

    [TestMethod]
    public void Set_LabelFlagsAndVisibility()
    {
        var (form, result) = Edit(new SetControlOperation("name") { Texts = new Dictionary<int, string> { [1031] = "Name DE" }, ShowLabel = false, Disabled = true, Visible = false });

        var cell = form.FindControl("name")!.Cell;
        Assert.AreEqual(("Name DE", false, true, false), (cell.Labels[1031], cell.ShowLabel, cell.Control!.Disabled, cell.Visible));
        Assert.AreEqual("main columns 2: rate 1.1, code 2.1, score 2.2, count 2.3", Section(form, "main"));
        CollectionAssert.AreEqual(new[] { "main" }, result.Sections.ToArray());
    }

    [TestMethod]
    public void Set_ColumnSpan_TurnsAColumnSectionIntoATable_AndKeepsEveryCellInItsSlot()
    {
        var (form, _) = Edit([new RemoveControlOperation("score", false), new RemoveControlOperation("count", false), new SetControlOperation("rate") { ColSpan = 2 }]);

        Assert.AreEqual("main table 2: name 1.1, code 2.1, rate 1.2", Section(form, "main"));
        Assert.IsFalse(form.FindControl("flag")!.Cell.Visible);
        Assert.AreEqual(1, form.FindSection("main")!.Value.Section.Rows[2].Cells.Count);
    }

    [TestMethod]
    public void Set_ColumnSpanBackToOne_TurnsATableIntoColumns_AndHiddenCellsTakeFreeSlots()
    {
        var (form, _) = Edit(new SetControlOperation("color") { ColSpan = 1 });

        Assert.AreEqual("grid columns 3: color 1.1, amount 1.2, website 2.1, due 3.1", Section(form, "grid"));
        var tags = FormLayout.Resolve(form.FindSection("grid")!.Value.Section).Placements.Single(placement => placement.Cell.Name == "tags");
        Assert.AreEqual(FormCellState.Hidden, tags.State);
    }

    [TestMethod]
    public void Set_SpanIntoOtherCells_IsRefused()
    {
        Throws("customizing.form.slotOccupied", () => Edit(new SetControlOperation("name") { ColSpan = 2 }));
        Throws("customizing.form.slotOccupied", () => Edit(new SetControlOperation("due") { ColSpan = 2 }));
    }

    [TestMethod]
    public void Set_SpanOfAHiddenTableCell_OnlyChangesItsAttributes()
    {
        var (form, _) = Edit(new SetControlOperation("tags") { ColSpan = 3, RowSpan = 2 });

        Assert.AreEqual((3, 2), (form.FindControl("tags")!.Cell.ColSpan, form.FindControl("tags")!.Cell.RowSpan));
    }

    [TestMethod]
    public void Section_ColumnCountChange_ReflowsInReadingOrder()
    {
        var (form, result) = Edit([new UpdateSectionOperation("main") { Columns = 1 }, new UpdateSectionOperation("side") { Columns = 2 }, new UpdateSectionOperation("grid") { Columns = 2 }]);

        Assert.AreEqual("main columns 1: name 1.1, rate 1.2, code 1.3, score 1.4, count 1.5", Section(form, "main"));
        Assert.AreEqual("side columns 2: ownerid 1.1, notes 2.1", Section(form, "side"));
        Assert.AreEqual("grid table 2: color 1.1, due 1.2, amount 2.2, website 1.3", Section(form, "grid"));
        Assert.AreEqual("1", (string?)form.FindSection("main")!.Value.Section.Element.Attribute("columns"));
        CollectionAssert.AreEqual(new[] { "main", "side", "grid" }, result.Sections.ToArray());
    }

    [TestMethod]
    public void Section_ColumnCount_MustBeOneToFour()
    {
        Throws("customizing.form.columnsInvalid", () => Edit(new UpdateSectionOperation("main") { Columns = 5 }));
        Throws("customizing.form.columnsInvalid", () => Edit(new AddSectionOperation("new_section", "general", Label, 0)));
    }

    [TestMethod]
    public void Section_LabelAndFlags()
    {
        var (form, _) = Edit(new UpdateSectionOperation("main") { Texts = new Dictionary<int, string> { [1031] = "Haupt" }, ShowLabel = false, Visible = false });

        var section = form.FindSection("main")!.Value.Section;
        Assert.AreEqual(("Main", "Haupt", false, false), (section.Labels[1033], section.Labels[1031], section.ShowLabel, section.Visible));
    }

    [TestMethod]
    public void AddSection_InATabColumn_OrNextToASection()
    {
        var (form, result) = Edit([
            new AddSectionOperation("first", "general", Label, 2) { TabColumn = 2 },
            new AddSectionOperation("second", "general", Label, 1) { Before = "main", ShowLabel = false },
            new AddSectionOperation("third", "details", Label, 3) { After = "grid" },
            Field("extra1", new FormPlacement { Section = "first", Column = 2 })]);

        var general = form.FindTab("general")!;
        CollectionAssert.AreEqual(new[] { "second", "main", "side", "first" }, general.Sections.Select(section => section.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "grid", "third", "extra" }, form.FindTab("details")!.Sections.Select(section => section.Name).ToArray());
        Assert.AreEqual("first columns 2: extra1 2.1", Section(form, "first"));
        Assert.AreEqual("third columns 3: ", Section(form, "third"));
        var second = form.FindSection("second")!.Value.Section;
        Assert.AreEqual(("New", false, "1", "0"), (second.Labels[1033], second.ShowLabel, second.DeclaredColumns, (string?)second.Element.Attribute("IsUserDefined")));
        CollectionAssert.AreEqual(new[] { "first", "second", "third" }, result.Sections.ToArray());
    }

    [TestMethod]
    public void AddSection_Problems()
    {
        Throws("customizing.form.duplicateId", () => Edit(new AddSectionOperation("MAIN", "general", Label, 1)));
        Throws("customizing.form.nameInvalid", () => Edit(new AddSectionOperation("1st", "general", Label, 1)));
        Throws("customizing.form.tabUnknown", () => Edit(new AddSectionOperation("s", "nope", Label, 1)));
        Throws("customizing.form.tabColumnInvalid", () => Edit(new AddSectionOperation("s", "general", Label, 1) { TabColumn = 3 }));
        Throws("customizing.form.tabColumnInvalid", () => Edit(new AddSectionOperation("s", "general", Label, 1) { TabColumn = 0 }));
        Throws("customizing.form.sectionUnknown", () => Edit(new AddSectionOperation("s", "general", Label, 1) { After = "grid" }));
    }

    [TestMethod]
    public void MoveSection_ToAnotherTab_AndWithinItsTab()
    {
        var (form, _) = Edit([new MoveSectionOperation("grid", "general") { Before = "side" }, new MoveSectionOperation("side", null) { Before = "grid" }]);

        CollectionAssert.AreEqual(new[] { "main", "side", "grid" }, form.FindTab("general")!.Sections.Select(section => section.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "side", "grid" }, form.FindTab("general")!.Columns[1].Sections.Select(section => section.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "extra" }, form.FindTab("details")!.Sections.Select(section => section.Name).ToArray());
        Throws("customizing.form.lastElement", () => Edit(new MoveSectionOperation("main", "details")));
        Throws("customizing.form.sectionUnknown", () => Edit(new MoveSectionOperation("header", null)));
    }

    [TestMethod]
    public void RemoveSection_RemovesItsCells_AndChecksRequiredColumns()
    {
        var (form, result) = Edit(new RemoveSectionOperation("extra", false));

        Assert.IsNull(form.FindSection("extra"));
        Assert.IsNull(form.FindControl("createdon"));
        CollectionAssert.AreEqual(new[] { "extra" }, result.Sections.ToArray());
        Throws("customizing.form.lastElement", () => Edit(new RemoveSectionOperation("side", false)));
        Throws("customizing.form.sectionUnknown", () => Edit(new RemoveSectionOperation("header", false)));

        var required = FormDocument.Parse(Form);
        Throws("customizing.form.requiredRemoved", () => FormEditor.Apply(required, [new RemoveSectionOperation("extra", false)], Options("createdon")));
        Assert.AreEqual(1, FormEditor.Apply(FormDocument.Parse(Form), [new RemoveSectionOperation("extra", true)], Options("createdon")).RemovedRequired.Count);
    }

    [TestMethod]
    public void AddTab_WithOneSectionPerColumn()
    {
        var (form, result) = Edit([
            new AddTabOperation("more", Label, [30, 70]) { After = "general" },
            new AddTabOperation("first", Label, [100]) { Before = "general" },
            new AddTabOperation("last", Label, [100]),
            Field("extra1", new FormPlacement { Section = "more_section_2" })]);

        CollectionAssert.AreEqual(new[] { "first", "general", "more", "details", "last" }, form.Tabs.Select(tab => tab.Name).ToArray());
        var more = form.FindTab("more")!;
        CollectionAssert.AreEqual(new[] { "30%", "70%" }, more.Columns.Select(column => column.Width).ToArray());
        Assert.AreEqual(("New", true, true), (more.Labels[1033], more.Expanded, more.ShowLabel));
        Assert.AreEqual("more_section_2 columns 1: extra1 1.1", Section(form, "more_section_2"));
        CollectionAssert.AreEqual(new[] { "more_section_1", "more_section_2", "first_section_1", "last_section_1" }, result.Sections.ToArray());
    }

    [TestMethod]
    public void AddTab_Problems()
    {
        Throws("customizing.form.duplicateId", () => Edit(new AddTabOperation("General", Label, [100])));
        Throws("customizing.form.widthsInvalid", () => Edit(new AddTabOperation("t", Label, [50, 40])));
        Throws("customizing.form.widthsInvalid", () => Edit(new AddTabOperation("t", Label, [])));
        Throws("customizing.form.widthsInvalid", () => Edit(new AddTabOperation("t", Label, [20, 20, 20, 20, 20])));
        Throws("customizing.form.widthsInvalid", () => Edit(new AddTabOperation("t", Label, [0, 100])));
        Throws("customizing.form.nameInvalid", () => Edit(new AddTabOperation("t-1", Label, [100])));
        Throws("customizing.form.tabUnknown", () => Edit(new AddTabOperation("t", Label, [100]) { After = "nope" }));
    }

    [TestMethod]
    public void UpdateMoveAndRemoveTabs()
    {
        var (form, result) = Edit([
            new UpdateTabOperation("details") { Texts = new Dictionary<int, string> { [1033] = "More" }, Visible = false, Expanded = false, ShowLabel = false },
            new MoveTabOperation("details") { Before = "general" }]);

        var details = form.Tabs[0];
        Assert.AreEqual(("details", "More", "Details DE", false, false, false), (details.Name, details.Labels[1033], details.Labels[1031], details.Visible, details.Expanded, details.ShowLabel));
        Assert.AreEqual(0, result.Sections.Count);
        Assert.AreEqual("general", Edit(new MoveTabOperation("general") { After = "details" }).Form.Tabs[1].Name);
        Throws("customizing.form.placementMissing", () => Edit(new MoveTabOperation("general")));

        var (removed, changed) = Edit(new RemoveTabOperation("details", false));
        CollectionAssert.AreEqual(new[] { "general" }, removed.Tabs.Select(tab => tab.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "grid", "extra" }, changed.Sections.ToArray());
        Throws("customizing.form.lastElement", () => Edit([new RemoveTabOperation("details", false), new RemoveTabOperation("general", false)]));
        Throws("customizing.form.requiredRemoved", () => FormEditor.Apply(FormDocument.Parse(Form), [new RemoveTabOperation("details", false)], Options("due")));
        Assert.AreEqual(1, FormEditor.Apply(FormDocument.Parse(Form), [new RemoveTabOperation("details", true)], Options("due")).RemovedRequired.Count);
    }

    [TestMethod]
    public void AddSubgridAndSpacer()
    {
        var view = Guid.Parse("0d5d377b-5e7c-47b5-bab1-a5cb8b4ac105");
        var (form, result) = Edit([
            new AddSubgridOperation("Contacts", "contact", view, "account_contacts", 5, Label, new FormPlacement { Section = "extra" }),
            new AddSubgridOperation("AllContacts", "contact", view, null, 4, Label, new FormPlacement { Section = "extra" }),
            new AddSpacerOperation(new FormPlacement { Before = "createdon" })]);

        var control = form.FindControl("Contacts")!.Cell.Control!;
        Assert.AreEqual((FormControlKinds.Subgrid, "contact", "{0D5D377B-5E7C-47B5-BAB1-A5CB8B4AC105}", "account_contacts", "5"), (control.Kind, control.Parameter("TargetEntityType"), control.Parameter("ViewId"), control.Parameter("RelationshipName"), control.Parameter("RecordsPerPage")));
        Assert.AreEqual(string.Empty, form.FindControl("AllContacts")!.Cell.Control!.Parameter("RelationshipName"));
        Assert.AreEqual("extra columns 1: spacer_1 1.1, createdon 1.2, Contacts 1.3, AllContacts 1.4", Section(form, "extra"));
        Assert.IsTrue(form.FindControl("spacer_1")!.Cell.IsSpacer);
        Assert.AreEqual("spacer_2", Edit([new AddSpacerOperation(new FormPlacement { Section = "main" }), new AddSpacerOperation(new FormPlacement { Section = "main" })]).Result.Placed[1].Control);
        CollectionAssert.AreEqual(new[] { "Contacts", "AllContacts", "spacer_1" }, result.Placed.Select(position => position.Control).ToArray());
        Throws("customizing.form.duplicateId", () => Edit(new AddSubgridOperation("name", "contact", view, null, 4, Label, new FormPlacement { Section = "extra" })));
        Throws("customizing.form.nameInvalid", () => Edit(new AddSubgridOperation("a b", "contact", view, null, 4, Label, new FormPlacement { Section = "extra" })));
    }

    [TestMethod]
    public void Edit_KeepsEventsAndUnknownParts()
    {
        var (form, _) = Edit(Field("extra1", new FormPlacement { Section = "main" }));

        Assert.AreEqual("onload", (string?)form.Root.Element("events")!.Element("event")!.Attribute("name"));
        Assert.AreEqual("111", (string?)form.Root.Element("header")!.Attribute("columns"));
    }

    [TestMethod]
    public void Edit_OfASectionWithADroppedCell_IsRefused()
    {
        var form = FormLayoutTests.Probe("e");

        var error = Assert.ThrowsExactly<D365Exception>(() => FormEditor.Apply(form, [Field("x", new FormPlacement { Section = "S6" })], Options()));

        Assert.AreEqual(("customizing.form.cellDropped", "createdon", "S6"), (error.ErrorCode, Arg(error, "control"), Arg(error, "section")));
    }

    [TestMethod]
    public void Edit_ThatDuplicatesIds_IsRefused()
    {
        var form = FormDocument.Parse(Form);
        var duplicate = new XElement(form.FindControl("name")!.Cell.Element);
        form.FindControl("code")!.Cell.Element.AddAfterSelf(duplicate);

        Throws("customizing.form.duplicateId", () => FormEditor.Apply(form, [], Options()));
    }

    [TestMethod]
    public void EmptyCellsOfNewRows_UseTheFormsFirstLanguage()
    {
        var form = FormDocument.Parse(Form.Replace("languagecode=\"1033\"", "languagecode=\"1031\"", StringComparison.Ordinal));
        FormEditor.Apply(form, [Field("extra1", new FormPlacement { Section = "grid", Column = 1, Row = 3 })], Options());

        var empty = form.FindSection("grid")!.Value.Section.Rows[2].Cells.First(cell => cell.IsEmpty);
        Assert.AreEqual(1031, empty.Labels.Keys.Single());
        Assert.AreEqual(1031, form.FirstLanguage);
        Assert.AreEqual(1033, FormDocument.Parse("<form />").FirstLanguage);
        Assert.AreEqual("1", empty.Element.Attribute("id")!.Value.Last().ToString(CultureInfo.InvariantCulture) == "}" ? "1" : "0");
    }

    [TestMethod]
    public void Add_NextToAHiddenTableCell_GoesToTheEndOfTheSection()
    {
        var (form, _) = Edit(Field("extra1", new FormPlacement { After = "tags" }));

        Assert.AreEqual("grid table 3: color 1.1, due 3.1, amount 1.2, website 2.2, extra1 3.2", Section(form, "grid"));
    }

    [TestMethod]
    public void BareForm_GetsTabsColumnsSectionsAndRows()
    {
        var form = FormDocument.Parse("<form><tabs><tab name=\"t\"><columns><column /></columns></tab></tabs></form>");
        form.Root.Element("tabs")!.Remove();

        FormEditor.Apply(
            form,
            [new AddTabOperation("a", Label, [100]), new AddSectionOperation("s", "a", Label, 1), new UpdateSectionOperation("s") { Columns = 2 }, Field("x", new FormPlacement { Section = "s", Column = 2 })],
            Options());
        var bare = FormDocument.Parse("<form><tabs><tab name=\"t\"><columns><column /></columns></tab></tabs></form>");
        FormEditor.Apply(bare, [new AddSectionOperation("s", "t", Label, 1)], Options());

        CollectionAssert.AreEqual(new[] { "a_section_1", "s" }, form.FindTab("a")!.Sections.Select(section => section.Name).ToArray());
        Assert.AreEqual("s columns 2: x 2.1", Section(form, "s"));
        Assert.AreEqual("s", bare.FindTab("t")!.Sections.Single().Name);
        FormEditor.Apply(form, [new UpdateSectionOperation("a_section_1") { Columns = 3 }, new UpdateSectionOperation("a_section_1") { Columns = 2 }], Options());
        Assert.AreEqual(2, form.FindSection("a_section_1")!.Value.Section.Rows.Single().Cells.Count);
    }

    [TestMethod]
    public void Placed_ReportsFinalPositionsOnce_AndLeavesOutRemovedOrHiddenAtZero()
    {
        var (_, result) = Edit([
            Field("extra1", new FormPlacement { Section = "side" }),
            Field("extra2", new FormPlacement { Before = "extra1" }),
            new MoveControlOperation("extra1", new FormPlacement { Before = "ownerid" }),
            new SetControlOperation("extra1") { Visible = false },
            new RemoveControlOperation("extra2", false)]);

        Assert.AreEqual(new FormPosition("extra1", "general", "side", 0, 0), result.Placed.Single());
    }
}
