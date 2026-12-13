// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using D365Tools.Solutions.Customizing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Solutions.Tests.Customizing;

/// <summary>
/// The grid of one section, written back as XML rows. Rows are given and compared as text: rows separated by <c>|</c>,
/// cells by spaces; <c>~</c> marks a hidden cell, <c>_id</c> an empty cell with its id, <c>:c2</c> and <c>:r2</c> the
/// colspan and rowspan attributes. New empty cells get the ids n1, n2 and so on.
/// </summary>
[TestClass]
public sealed class FormGridTests
{
    [TestMethod]
    public void IsFree_ASlotRightOfAnItem_DoesNotOverlapIt()
    {
        var (_, grid) = Grid("_f b");

        Assert.IsTrue(grid.IsFree(0, 0, 1, 1));
        Assert.IsFalse(grid.IsFree(0, 1, 1, 1));
    }

    [TestMethod]
    public void Detach_AHiddenCellAtTheEndOfATableRow()
    {
        var (section, grid) = Grid("x:c2 | a ~h");

        grid.Detach(Cell(section, "h"));
        grid.Write();

        Assert.AreEqual("x:c2 | a _n1", Rows(section));
    }

    [TestMethod]
    public void Remove_InATable_PassesHiddenCellsToTheNextCellOfTheRow_AndForgetsThem()
    {
        var (section, grid) = Grid("x y:c2 | ~h a b c");
        var a = grid.Find(Cell(section, "a"))!;

        grid.Remove(a);
        grid.Place(a, 2, 0);
        grid.Write();

        Assert.AreEqual("x y:c2 | _n1 ~h b c | a _n2 _n3", Rows(section));
    }

    [TestMethod]
    public void Remove_InATable_DeletesTheBlankRow_AndMovesTheRowsBelowUp()
    {
        var (section, grid) = Grid("x:c2 _e ~t | a _f | b ~h | c _g ~k");

        grid.Remove(grid.Find(Cell(section, "a"))!);
        grid.Write();

        Assert.AreEqual("x:c2 _e ~t | b _n1 _n2 ~h | c _g _n3 ~k", Rows(section));
    }

    [TestMethod]
    public void Remove_TheLastCellOfATableRow_KeepsTheRowsAbove()
    {
        var (section, grid) = Grid("x:c2 | a b");

        grid.Remove(grid.Find(Cell(section, "b"))!);
        grid.Write();

        Assert.AreEqual("x:c2 | a _n1", Rows(section));
    }

    [TestMethod]
    public void Remove_KeepsARowWithHiddenCells()
    {
        var (section, grid) = Grid("x:c2 | a ~h");

        grid.Remove(grid.Find(Cell(section, "a"))!);
        grid.Write();

        Assert.AreEqual("x:c2 | ~h", Rows(section));
    }

    [TestMethod]
    public void InsertRow_GrowsSpansAcrossIt_AndMovesEverythingBelow()
    {
        var (section, grid) = Grid("x:c2 | a:r2 b | c ~h | d _f ~k");

        grid.InsertRow(2);
        grid.Write();

        Assert.AreEqual("x:c2 | a:r3 b | _n1 | c ~h | d _f ~k", Rows(section));
    }

    [TestMethod]
    public void Reflow_IntoColumns_StartsWithNewBlanks()
    {
        var (section, grid) = Grid("a _f | b c");

        grid.Reflow(4);
        grid.Write();

        Assert.AreEqual("a b c _n1", Rows(section));
    }

    [TestMethod]
    public void Reflow_ATable_KeepsTheReadingOrder()
    {
        var (section, grid) = Grid("a b:c2 | c");

        grid.Reflow(2);
        grid.Write();

        Assert.AreEqual("a _n1 | b:c2 | c _n2", Rows(section));
    }

    [TestMethod]
    public void Write_ColumnsBecomingATable_HiddenCellsRideTheNextCellOfTheirRow()
    {
        var (section, grid) = Grid("~h a b | c d e | ~t");
        var wide = new XElement("cell", new XAttribute("id", "z"), new XAttribute("colspan", "2"), new XElement("control", new XAttribute("id", "z")));

        grid.Place(new FormGridItem(wide, 0, 0), 3, 0);
        grid.Write();

        Assert.AreEqual("_n1 ~h a b | c d e | ~t | z:c2 _n2", Rows(section));
    }

    [TestMethod]
    public void Write_ATableBecomingColumns_HiddenCellsTakeFreeSlots()
    {
        var (section, grid) = Grid("x:c2 | a ~h | b c ~k");

        grid.Find(Cell(section, "x"))!.ColSpan = 1;
        grid.Write();

        Assert.AreEqual("x:c1 _n1 | a ~h | b c | ~k _n2", Rows(section));
    }

    [TestMethod]
    public void Write_AHiddenSpanningCell_KeepsTheTable()
    {
        var (section, grid) = Grid("a b ~h:c2");

        grid.Write();

        Assert.AreEqual("a b ~h:c2", Rows(section));
    }

    [TestMethod]
    public void Write_ASectionWithoutRows_GetsThem()
    {
        var section = Parse(null);
        var grid = FormGrid.Read(section, Ids(), 1033);

        grid.Place(new FormGridItem(new XElement("cell", new XElement("control", new XAttribute("id", "z"))), 0, 0), 0, 0);
        grid.Write();

        Assert.AreEqual("z", Rows(section));
    }

    [TestMethod]
    public void Write_WithoutCells_KeepsOneRowAndReusesItsBlanks()
    {
        var (section, grid) = Grid("a _f");

        grid.Remove(grid.Find(Cell(section, "a"))!);
        grid.Write();

        Assert.AreEqual("_f _n1", Rows(section));
    }

    [TestMethod]
    public void Write_ARowSpanBelowTheLastRow_GetsItsRow()
    {
        var (section, grid) = Grid("a:r2 b");

        grid.Write();

        Assert.AreEqual("a:r2 b | _n1", Rows(section));
    }

    private static (FormSection Section, FormGrid Grid) Grid(string rows)
    {
        var section = Parse(rows);
        return (section, FormGrid.Read(section, Ids(), 1033));
    }

    private static Func<string> Ids()
    {
        var next = 0;
        return () => "n" + (++next).ToString(CultureInfo.InvariantCulture);
    }

    private static FormSection Parse(string? rows)
    {
        var xml = rows is null ? string.Empty : "<rows>" + string.Concat(rows.Split('|').Select(row => "<row>" + string.Concat(row.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(CellXml)) + "</row>")) + "</rows>";
        var form = FormDocument.Parse("<form><tabs><tab name=\"t\"><columns><column width=\"100%\"><sections><section name=\"s\">" + xml + "</section></sections></column></columns></tab></tabs></form>");
        return form.FindSection("s")!.Value.Section;
    }

    private static string CellXml(string token)
    {
        var parts = token.Split(':');
        var name = parts[0].TrimStart('~');
        var cell = new XElement("cell", new XAttribute("id", name.TrimStart('_')));
        if (parts[0].StartsWith('~'))
        {
            cell.Add(new XAttribute("visible", "false"));
        }

        foreach (var span in parts.Skip(1))
        {
            cell.Add(new XAttribute(span[0] == 'c' ? "colspan" : "rowspan", span[1..]));
        }

        if (!name.StartsWith('_'))
        {
            cell.Add(new XElement("control", new XAttribute("id", name), new XAttribute("datafieldname", name)));
        }

        return cell.ToString(SaveOptions.DisableFormatting);
    }

    private static XElement Cell(FormSection section, string control) =>
        section.Element.Descendants("control").First(element => (string?)element.Attribute("id") == control).Parent!;

    private static string Rows(FormSection section) =>
        string.Join(" | ", section.Element.Element("rows")!.Elements("row").Select(row => string.Join(" ", row.Elements("cell").Select(Token))));

    private static string Token(XElement cell)
    {
        var text = new StringBuilder();
        text.Append((string?)cell.Attribute("visible") == "false" ? "~" : string.Empty);
        text.Append(cell.Element("control") is { } control ? (string?)control.Attribute("id") : "_" + (string?)cell.Attribute("id"));
        text.Append(cell.Attribute("colspan") is { } colspan ? ":c" + colspan.Value : string.Empty);
        text.Append(cell.Attribute("rowspan") is { } rowspan ? ":r" + rowspan.Value : string.Empty);
        return text.ToString();
    }
}
