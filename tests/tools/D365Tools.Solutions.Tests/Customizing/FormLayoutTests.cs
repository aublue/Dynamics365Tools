// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Linq;
using D365Tools.Solutions.Customizing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Solutions.Tests.Customizing;

/// <summary>
/// The resolver against forms that were rendered by the Unified Interface of a Dataverse 9.1 server (1600 px wide
/// browser): the expected positions are the ones measured on the page (column.row, 1-based, per section in stacked
/// order).
/// </summary>
[TestClass]
public sealed class FormLayoutTests
{
    internal static FormDocument Probe(string name) =>
        FormDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "FormFixtures", "uci-probe-" + name + ".xml")));

    internal static string Describe(FormSection section)
    {
        var layout = FormLayout.Resolve(section);
        var shown = layout.Shown.Select(placement => placement.Cell.Name + " " + (placement.Column + 1) + "." + (placement.Line + 1));
        return section.Name + " " + layout.Mode.ToString().ToLowerInvariant() + " " + layout.ColumnCount + ": " + string.Join(", ", shown);
    }

    private static string[] Sections(string probe) =>
        [.. Probe(probe).Tabs.SelectMany(tab => tab.Sections).Select(Describe)];

    [TestMethod]
    public void TableSection_RowSpanBlocksBelow_HiddenCellsMoveTheRowLeft_EmptyCellsKeepTheirSlot()
    {
        CollectionAssert.AreEqual(
            new[]
            {
                "S1 table 2: dtm5_name 1.1, dtm5_code 2.1, dtm5_count 1.2, dtm5_rate 1.3, dtm5_score 2.3, dtm5_due 2.4, dtm5_amount 1.5, dtm5_website 2.6, spacer_a 1.7, dtm5_tags 2.7",
                "S2 columns 1: ownerid 1.1, dtm5_notes 1.2, dtm5_size 1.3",
                "S3 table 3: createdon 1.1, modifiedon 2.1, createdby 3.1, statuscode 1.2, modifiedby 3.2, dtm5_color 1.3, statecode 2.3",
            },
            Sections("a"));
    }

    [TestMethod]
    public void TableSection_TakesAsManyColumnsAsTheWidestRow_AndIgnoresTheDeclaredCount()
    {
        var sections = Sections("b");

        Assert.AreEqual("S1 table 3: dtm5_name 1.1, dtm5_code 2.1, dtm5_website 3.1, dtm5_rate 1.2, dtm5_score 2.2, dtm5_due 2.3, dtm5_amount 3.3, dtm5_count 1.4, dtm5_tags 1.5, dtm5_size 1.6", sections[0]);
        Assert.AreEqual("S3 table 4: modifiedon 1.1, createdby 2.1, modifiedby 3.1, statuscode 4.1, statecode 1.2, spacer_b 4.2", sections[2]);
    }

    [TestMethod]
    public void ColumnSection_ListsEachColumn_HiddenAndEmptyCellsTakeNoSpace()
    {
        CollectionAssert.AreEqual(
            new[]
            {
                "S1 columns 2: dtm5_notes 1.1, dtm5_score 1.2, dtm5_due 1.3, dtm5_name 2.1, dtm5_rate 2.2, dtm5_count 2.3, dtm5_amount 2.4",
                "S2 columns 4: modifiedon 1.1, statecode 1.2, createdby 2.1, dtm5_size 2.2, modifiedby 3.1, statuscode 4.1",
                "S3 table 3: dtm5_color 1.1, createdon 3.1, dtm5_website 1.2, dtm5_tags 2.2, dtm5_flag 3.2",
                "S4 columns 3: ownerid 1.1, createdonbehalfby 2.1, modifiedonbehalfby 3.1",
            },
            Sections("c"));
    }

    [TestMethod]
    public void HiddenColumnSpan_MakesATable_RowSpanAloneKeepsColumns()
    {
        CollectionAssert.AreEqual(
            new[]
            {
                "S1 table 2: dtm5_rate 1.1, dtm5_score 1.2, dtm5_count 2.2",
                "S2 columns 2: dtm5_name 1.1, dtm5_due 2.1, dtm5_amount 2.2",
                "S3 table 2: dtm5_color 1.1, dtm5_website 1.2, dtm5_tags 2.2",
                "S4 columns 3: modifiedon 1.1, statuscode 1.2, createdby 2.1, statecode 2.2, modifiedby 3.1",
                "S5 columns 2: ownerid 1.1, createdonbehalfby 2.1",
                "S6 table 2: modifiedonbehalfby 1.1, createdon 1.2, dtm5_flag 2.2",
            },
            Sections("d"));
    }

    [TestMethod]
    public void ColumnSection_CountsTheCellsOfTheWidestRow_AndDropsCellsPushedPastIt()
    {
        var form = Probe("e");
        var sections = form.Tabs.SelectMany(tab => tab.Sections).ToList();

        CollectionAssert.AreEqual(
            new[]
            {
                "S1 columns 2: dtm5_notes 1.1, dtm5_rate 1.2, dtm5_code 2.1, dtm5_score 2.2",
                "S2 columns 1: dtm5_name 1.1, dtm5_due 1.2",
                "S3 columns 2: dtm5_color 1.1, dtm5_tags 1.2, dtm5_website 2.1",
                "S4 columns 2: modifiedon 1.1, statuscode 1.2, createdby 2.1, modifiedby 2.2, statecode 2.3",
                "S5 columns 2: ownerid 1.1, spacer_c 1.2, dtm5_amount 1.3, createdonbehalfby 2.1, dtm5_count 2.2, dtm5_size 2.3",
                "S6 columns 2: modifiedonbehalfby 1.1, dtm5_flag 2.1",
            },
            sections.Select(Describe).ToArray());
        var dropped = FormLayout.Resolve(sections[5]).Placements.Single(placement => placement.Cell.Name == "createdon");
        Assert.AreEqual((FormCellState.Dropped, 1, 2, -1, -1), (dropped.State, dropped.Row, dropped.GridColumn, dropped.Column, dropped.Line));
    }

    [TestMethod]
    public void Placements_KeepTheXmlGridPositions_ForTheLegacyClient()
    {
        var section = Probe("a").Tabs[0].Sections.First();
        var placements = FormLayout.Resolve(section).Placements;

        var flag = placements.Single(placement => placement.Cell.Name == "dtm5_flag");
        var amount = placements.Single(placement => placement.Cell.Name == "dtm5_amount");
        var due = placements.Single(placement => placement.Cell.Name == "dtm5_due");
        var empty = placements.Single(placement => placement.Cell.IsEmpty);

        Assert.AreEqual((FormCellState.Hidden, 4, 0, -1, -1, -1), (flag.State, flag.Row, flag.GridColumn, flag.Column, flag.Line, flag.Order));
        Assert.AreEqual((4, 1, 0, 4), (amount.Row, amount.GridColumn, amount.Column, amount.Line));
        Assert.AreEqual((3, 1), (due.Row, due.GridColumn));
        Assert.AreEqual((FormCellState.Empty, 0, 5, -1), (empty.State, empty.Column, empty.Line, empty.Order));
        Assert.IsTrue(empty.TakesSpace);
    }

    [TestMethod]
    public void RowSpan_SpansTheRenderedLinesItCovers()
    {
        var section = Probe("a").Tabs[0].Sections.First();
        var layout = FormLayout.Resolve(section);

        Assert.AreEqual(2, layout.Placements.Single(placement => placement.Cell.Name == "dtm5_rate").LineSpan);
        Assert.AreEqual(7, layout.LineCount);
        Assert.AreEqual(660, layout.StackBelowWidth);
    }

    [TestMethod]
    public void StackedOrder_IsRowByRowForTables_AndColumnByColumnForColumns()
    {
        var table = FormLayout.Resolve(Probe("c").Tabs[0].Sections.ElementAt(2));
        var columns = FormLayout.Resolve(Probe("c").Tabs[0].Sections.ElementAt(1));

        CollectionAssert.AreEqual(new[] { "dtm5_color", "createdon", "dtm5_website", "dtm5_tags", "dtm5_flag" }, table.Shown.Select(placement => placement.Cell.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "modifiedon", "statecode", "createdby", "dtm5_size", "modifiedby", "statuscode" }, columns.Shown.Select(placement => placement.Cell.Name).ToArray());
        Assert.AreEqual(0, FormLayout.Resolve(Probe("a").Tabs[0].Sections.ElementAt(1)).StackBelowWidth);
    }

    [TestMethod]
    public void EmptySection_HasNoColumnsAndNoLines()
    {
        var form = FormDocument.Parse("<form><tabs><tab name=\"t\"><columns><column><sections><section name=\"s\" /></sections></column></columns></tab></tabs></form>");
        var layout = FormLayout.Resolve(form.Tabs[0].Sections.Single());

        Assert.AreEqual((FormSectionMode.Columns, 0, 0), (layout.Mode, layout.ColumnCount, layout.LineCount));
    }
}
