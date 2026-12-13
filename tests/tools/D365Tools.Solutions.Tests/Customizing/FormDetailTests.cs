// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Solutions.Customizing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Solutions.Tests.Customizing;

/// <summary>Edge cases of the form model, layout, map, checks and operations.</summary>
[TestClass]
public sealed class FormDetailTests
{
    private const string Text = "{4273EDBD-AC1D-40D3-9FB2-095C621B552D}";

    private static readonly Dictionary<int, string> Label = new() { [1033] = "New" };

    private static readonly HashSet<string> NoneRequired = [];

    [TestMethod]
    public void Checks_IgnoreMissingIdsAndNames()
    {
        const string Tab = "<tab><columns><column><sections><section><rows><row><cell><control classid=\"" + Text + "\" /></cell><cell /></row></rows></section><section /></sections></column></columns></tab>";
        var form = FormDocument.Parse("<form><tabs>" + Tab + Tab + "</tabs></form>");

        Assert.IsFalse(FormChecks.Check(form, "t", null).Any(problem => problem.ErrorCode == "customizing.form.duplicateId"));
    }

    [TestMethod]
    public void Layout_OfAForeignCell_IsNull_AndCellsNotShownHaveNoPosition()
    {
        var section = Section("<row><cell id=\"e\" /><cell id=\"a\"><control id=\"a\" /></cell></row>");
        var layout = FormLayout.Resolve(section);

        Assert.IsNull(layout.Of(new FormCell(new XElement("cell"))));
        var empty = layout.Placements[0];
        Assert.AreEqual((FormCellState.Empty, -1, -1, -1), (empty.State, empty.Column, empty.Line, empty.Order));
    }

    [TestMethod]
    public void Layout_ACellSpanningRowsAndColumns_BlocksAllItsSlots()
    {
        var section = Section(
            "<row><cell id=\"a\" colspan=\"2\" rowspan=\"2\"><control id=\"a\" /></cell><cell id=\"b\"><control id=\"b\" /></cell></row>"
            + "<row><cell id=\"c\"><control id=\"c\" /></cell></row>");

        Assert.AreEqual((2, 1), Position(section, "c"));
    }

    [TestMethod]
    public void Map_TitlesHeaderFooterAndUnnamedSections_EmptyStripsAndGrids()
    {
        var form = FormDocument.Parse(
            "<form><tabs><tab><labels><label description=\"T\" languagecode=\"1033\" /></labels><columns><column width=\"100%\"><sections><section><labels><label description=\"S\" languagecode=\"1033\" /></labels></section></sections></column></columns></tab></tabs>"
            + "<header><rows><row><cell visible=\"false\"><control id=\"h\" /></cell><cell visible=\"false\"><control id=\"h2\" /></cell></row></rows></header>"
            + "<footer><rows><row><cell><control id=\"f\" /></cell></row></rows></footer></form>");

        Assert.AreEqual(
            "Header: -\nTab \"T\" (-) [100%]\n  Column 1 (100%)\n    Section \"S\" (-), columns layout, 0 columns\n    (empty)\nFooter: [other] f",
            FormMap.Render(form, NoneRequired));
        Assert.AreEqual("Header, columns layout, 2 columns", FormMap.Section(form.Header!, NoneRequired)[0]);
        Assert.AreEqual("Not shown: [other] h (hidden), [other] h2 (hidden)", FormMap.Section(form.Header!, NoneRequired)[^1]);
        Assert.AreEqual("Footer, columns layout, 1 column", FormMap.Section(form.Footer!, NoneRequired)[0]);
    }

    [TestMethod]
    public void Map_RowSpans_MarkOnlyTheSlotsTheyCover()
    {
        var section = Section(
            "<row><cell id=\"a\" colspan=\"2\"><control id=\"a\" /></cell><cell id=\"b\" rowspan=\"2\"><control id=\"b\" /></cell><cell id=\"c\"><control id=\"c\" /></cell></row>"
            + "<row><cell id=\"d\"><control id=\"d\" /></cell></row>");

        var lines = FormMap.Section(section, NoneRequired);

        Assert.AreEqual("| [other] d              |                        | ^                      |                        |", lines[3]);
        Assert.AreEqual("abcd", FormMap.Fit("abcd", 4));
    }

    [TestMethod]
    public void Model_Defaults()
    {
        var form = FormDocument.Parse(
            "<form><tabs><tab id=\"{11111111-0000-0000-0000-000000000001}\"><labels><label description=\"x\" /><label languagecode=\"1031\" /></labels>"
            + "<columns><column><sections><section id=\"{22222222-0000-0000-0000-000000000001}\"><rows><row><cell><control id=\"c\" /></cell></row></rows></section></sections></column></columns></tab>"
            + "<tab name=\"bare\" /></tabs></form>");
        var tab = form.Tabs[0];
        var section = tab.Sections.First();
        var cell = section.Cells.First();

        Assert.AreEqual(1031, form.FirstLanguage);
        Assert.AreEqual(string.Empty, FormLabels.Read(tab.Element)[1031]);
        Assert.AreEqual(("{11111111-0000-0000-0000-000000000001}", "bare"), (tab.Key, form.Tabs[1].Key));
        Assert.AreEqual(("{22222222-0000-0000-0000-000000000001}", "1"), (section.Key, section.DeclaredColumns));
        Assert.AreEqual((string.Empty, true), (cell.Control!.ClassId, cell.ShowLabel));
        Assert.AreEqual(0, form.Tabs[1].Columns.Count);
        Assert.IsFalse(FormDocument.Matches(string.Empty, string.Empty, string.Empty));
    }

    [TestMethod]
    public void FindControl_PrefersTheControlId_OverABoundColumn()
    {
        var form = FormDocument.Parse(
            "<form><tabs><tab name=\"t\"><columns><column><sections><section name=\"s\"><rows><row>"
            + "<cell><control id=\"x\" datafieldname=\"y\" /></cell><cell><control id=\"y\" datafieldname=\"z\" /></cell>"
            + "</row></rows></section></sections></column></columns></tab></tabs></form>");

        Assert.AreEqual("y", form.FindControl("y")!.Cell.Control!.Id);
    }

    [TestMethod]
    public void Labels_AreWrittenInLanguageOrder()
    {
        var form = Edit(new AddFieldOperation("extra1", FormControlClasses.Text, new Dictionary<int, string> { [1033] = "E", [1031] = "D" }, new FormPlacement { Section = "extra" }));

        CollectionAssert.AreEqual(new[] { "1031", "1033" }, form.FindControl("extra1")!.Cell.Element.Element("labels")!.Elements().Select(label => (string?)label.Attribute("languagecode")).ToArray());
    }

    [TestMethod]
    public void Duplicates_AreRefused_WithTheirKind()
    {
        Assert.AreEqual("control id", Kind(new AddSubgridOperation("name", "contact", Guid.Empty, null, 4, Label, new FormPlacement { Section = "extra" })));
        Assert.AreEqual("control id", Kind(new AddSubgridOperation("size", "contact", Guid.Empty, null, 4, Label, new FormPlacement { Section = "extra" })));
        Assert.AreEqual("section name", Kind(new AddSectionOperation("main", "details", Label, 1)));
        Assert.AreEqual("tab name", Kind(new AddTabOperation("general", Label, [100])));
    }

    [TestMethod]
    public void Tabs_TakeOneToFourColumnsOfAtLeastOnePercent()
    {
        Assert.AreEqual(4, Edit(new AddTabOperation("four", Label, [25, 25, 25, 25])).FindTab("four")!.Columns.Count);
        Assert.AreEqual(2, Edit(new AddTabOperation("thin", Label, [1, 99])).FindTab("thin")!.Columns.Count);
        var error = Assert.ThrowsExactly<D365Exception>(() => Edit(new AddTabOperation("wide", Label, [50, 60])));
        Assert.AreEqual(("customizing.form.widthsInvalid", "50, 60"), (error.ErrorCode, FormEditorTests.Arg(error, "widths")));
        Assert.AreEqual("4", Edit(new UpdateSectionOperation("extra") { Columns = 4 }).FindSection("extra")!.Value.Section.DeclaredColumns);
    }

    [TestMethod]
    public void Sections_GoBeforeTheirNeighbour_WhenBothAreGiven_AndNeedATabColumn()
    {
        var form = Edit(new AddSectionOperation("added", "details", Label, 1) { Before = "extra", After = "grid" });
        CollectionAssert.AreEqual(new[] { "grid", "added", "extra" }, form.FindTab("details")!.Sections.Select(section => section.Name).ToArray());

        var bare = FormDocument.Parse(FormEditorTests.Form.Replace("</tabs>", "<tab name=\"bare\" /></tabs>", StringComparison.Ordinal));
        var error = Assert.ThrowsExactly<D365Exception>(() => FormEditor.Apply(bare, [new AddSectionOperation("added", "bare", Label, 1)], FormEditorTests.Options()));
        Assert.AreEqual(("customizing.form.tabColumnInvalid", "1"), (error.ErrorCode, FormEditorTests.Arg(error, "column")));
        error = Assert.ThrowsExactly<D365Exception>(() => Edit(new AddSectionOperation("added", "details", Label, 1) { TabColumn = 3 }));
        Assert.AreEqual(("customizing.form.tabColumnInvalid", "3"), (error.ErrorCode, FormEditorTests.Arg(error, "column")));
    }

    [TestMethod]
    public void MoveControl_UsesTheBeforeAnchor_RefusesItselfAndDropsSpans()
    {
        var form = Edit(
            new SetControlOperation("count") { RowSpan = 2 },
            new MoveControlOperation("count", new FormPlacement { Before = "ownerid", After = "count" }));
        var moved = form.FindControl("count")!;
        Assert.AreEqual(("side", (string?)null), (moved.Section.Name, (string?)moved.Cell.Element.Attribute("rowspan")));

        var error = Assert.ThrowsExactly<D365Exception>(() => Edit(new MoveControlOperation("count", new FormPlacement { After = "count" })));
        Assert.AreEqual("customizing.form.placementMissing", error.ErrorCode);
    }

    [TestMethod]
    public void Results_ListTheSourceSectionOfMoves_AndRemovedRequiredColumnsInOrder()
    {
        var form = FormDocument.Parse(FormEditorTests.Form);
        var result = FormEditor.Apply(
            form,
            [
                new MoveSectionOperation("extra", "general"),
                new MoveControlOperation("website", new FormPlacement { Section = "side" }),
                new RemoveControlOperation("name", true),
                new RemoveControlOperation("code", true),
            ],
            FormEditorTests.Options("name", "code"));

        CollectionAssert.AreEqual(new[] { "extra", "grid", "side", "main" }, result.Sections.ToArray());
        CollectionAssert.AreEqual(new[] { "code", "name" }, result.RemovedRequired.ToArray());
    }

    [TestMethod]
    public void Placement_BeforeWins_AndTheEndOfATableColumnIsTheNewLastLine()
    {
        var result = FormEditor.Apply(
            FormDocument.Parse(FormEditorTests.Form),
            [
                new AddFieldOperation("extra1", FormControlClasses.Text, Label, new FormPlacement { Before = "name", After = "ownerid" }),
                new AddFieldOperation("extra2", FormControlClasses.Text, Label, new FormPlacement { Section = "grid", Column = 3, Row = 3 }),
            ],
            FormEditorTests.Options());

        Assert.AreEqual(new FormPosition("extra1", "general", "main", 1, 1), result.Placed[0]);
        Assert.AreEqual(new FormPosition("extra2", "details", "grid", 3, 3), result.Placed[1]);
    }

    [TestMethod]
    public void Insert_IntoAColumn_UsesTheFreeSlotRightAbove()
    {
        var form = FormDocument.Parse(
            "<form><tabs><tab name=\"t\"><columns><column><sections><section name=\"s\"><rows>"
            + "<row><cell id=\"a\"><control id=\"a\" /></cell><cell id=\"b\"><control id=\"b\" /></cell></row>"
            + "<row><cell id=\"f\" /><cell id=\"c\"><control id=\"c\" /></cell></row>"
            + "<row><cell id=\"d\"><control id=\"d\" /></cell><cell id=\"e\"><control id=\"e\" /></cell></row>"
            + "</rows></section></sections></column></columns></tab></tabs></form>");

        FormEditor.Apply(form, [new AddFieldOperation("x", FormControlClasses.Text, Label, new FormPlacement { Section = "s", Column = 1, Row = 2 })], FormEditorTests.Options());

        CollectionAssert.AreEqual(
            new[] { "a b", "x c", "d e" },
            form.FindSection("s")!.Value.Section.Rows.Select(row => string.Join(" ", row.Cells.Select(cell => cell.Name))).ToArray());
    }

    [TestMethod]
    public void Append_ToAColumn_GoesBelowItsLastCell()
    {
        var form = FormDocument.Parse(
            "<form><tabs><tab name=\"t\"><columns><column><sections><section name=\"s\"><rows>"
            + "<row><cell id=\"a\"><control id=\"a\" /></cell><cell id=\"b\"><control id=\"b\" /></cell></row>"
            + "<row><cell id=\"c\"><control id=\"c\" /></cell></row>"
            + "</rows></section></sections></column></columns></tab></tabs></form>");

        FormEditor.Apply(form, [new AddFieldOperation("x", FormControlClasses.Text, Label, new FormPlacement { Section = "s", Column = 2 })], FormEditorTests.Options());

        CollectionAssert.AreEqual(
            new[] { "a b", "c x" },
            form.FindSection("s")!.Value.Section.Rows.Select(row => string.Join(" ", row.Cells.Select(cell => cell.Name))).ToArray());
    }

    [TestMethod]
    public void Positions_OutsideTheSection_NameTheGivenColumnAndRow()
    {
        Assert.AreEqual(("9", "0"), Outside(new FormPlacement { Section = "main", Column = 9 }));
        Assert.AreEqual(("1", "0"), Outside(new FormPlacement { Section = "main", Row = 0 }));
        Assert.AreEqual(("1", "99"), Outside(new FormPlacement { Section = "main", Row = 99 }));
    }

    private static FormSection Section(string rows) =>
        FormDocument.Parse("<form><tabs><tab name=\"t\"><columns><column><sections><section name=\"s\"><rows>" + rows + "</rows></section></sections></column></columns></tab></tabs></form>")
            .FindSection("s")!.Value.Section;

    private static (int Column, int Line) Position(FormSection section, string control)
    {
        var placement = FormLayout.Resolve(section).Placements.Single(placement => placement.Cell.Name == control);
        return (placement.Column, placement.Line);
    }

    private static FormDocument Edit(params FormOperation[] operations)
    {
        var form = FormDocument.Parse(FormEditorTests.Form);
        FormEditor.Apply(form, operations, FormEditorTests.Options());
        return form;
    }

    private static string? Kind(FormOperation operation)
    {
        var error = Assert.ThrowsExactly<D365Exception>(() => Edit(operation));
        Assert.AreEqual("customizing.form.duplicateId", error.ErrorCode);
        return FormEditorTests.Arg(error, "kind");
    }

    private static (string?, string?) Outside(FormPlacement placement)
    {
        var error = Assert.ThrowsExactly<D365Exception>(() => Edit(new AddSpacerOperation(placement)));
        Assert.AreEqual("customizing.form.positionInvalid", error.ErrorCode);
        return (FormEditorTests.Arg(error, "column"), FormEditorTests.Arg(error, "row"));
    }
}
