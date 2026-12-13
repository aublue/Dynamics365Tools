// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Solutions.Customizing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Solutions.Tests.Customizing;

[TestClass]
public sealed class FormModelTests
{
    private static FormColumn Column(string name, string type, string? format = null, bool valid = true) =>
        new(name, type, format, false, valid, new Dictionary<int, string>());

    [TestMethod]
    [DataRow("String", null, FormControlClasses.Text)]
    [DataRow("String", "Email", FormControlClasses.Email)]
    [DataRow("String", "Url", FormControlClasses.Url)]
    [DataRow("String", "TickerSymbol", FormControlClasses.Ticker)]
    [DataRow("String", "TextArea", FormControlClasses.TextArea)]
    [DataRow("String", "Phone", FormControlClasses.Text)]
    [DataRow("Memo", null, FormControlClasses.TextArea)]
    [DataRow("Integer", null, FormControlClasses.WholeNumber)]
    [DataRow("Integer", "Duration", FormControlClasses.Duration)]
    [DataRow("Integer", "TimeZone", FormControlClasses.TimeZone)]
    [DataRow("Integer", "Language", FormControlClasses.Language)]
    [DataRow("BigInt", null, FormControlClasses.WholeNumber)]
    [DataRow("Decimal", null, FormControlClasses.DecimalNumber)]
    [DataRow("Double", null, FormControlClasses.FloatingPoint)]
    [DataRow("Money", null, FormControlClasses.Money)]
    [DataRow("DateTime", "DateOnly", FormControlClasses.DateTime)]
    [DataRow("Boolean", null, FormControlClasses.TwoOptions)]
    [DataRow("Picklist", null, FormControlClasses.Picklist)]
    [DataRow("State", null, FormControlClasses.Picklist)]
    [DataRow("Status", null, FormControlClasses.StatusReason)]
    [DataRow("MultiSelectPicklist", null, FormControlClasses.MultiSelect)]
    [DataRow("Lookup", null, FormControlClasses.Lookup)]
    [DataRow("Customer", null, FormControlClasses.Lookup)]
    [DataRow("Owner", null, FormControlClasses.Lookup)]
    [DataRow("PartyList", null, FormControlClasses.PartyList)]
    [DataRow("Uniqueidentifier", null, null)]
    [DataRow("Virtual", null, null)]
    public void ClassFor_FollowsTypeAndFormat(string type, string? format, string? expected)
    {
        Assert.AreEqual(expected, FormControlClasses.For(Column("x", type, format)));
    }

    [TestMethod]
    public void ClassFor_RegardingHasItsOwnLookup()
    {
        Assert.AreEqual(FormControlClasses.Regarding, FormControlClasses.For(Column("regardingobjectid", "Lookup")));
        Assert.AreEqual(FormControlClasses.Lookup, FormControlClasses.For(Column("regardingobjectid", "Customer")));
    }

    [TestMethod]
    [DataRow(FormControlClasses.Spacer, null, FormControlKinds.Spacer)]
    [DataRow(FormControlClasses.Subgrid, null, FormControlKinds.Subgrid)]
    [DataRow("{02d4264b-47e2-4b4c-aa95-f439f3f4d458}", null, FormControlKinds.Subgrid)]
    [DataRow(FormControlClasses.WebResource, null, FormControlKinds.WebResource)]
    [DataRow(FormControlClasses.IFrame, null, FormControlKinds.IFrame)]
    [DataRow(FormControlClasses.QuickView, "parentid", FormControlKinds.QuickView)]
    [DataRow(FormControlClasses.Notes, null, FormControlKinds.Notes)]
    [DataRow(FormControlClasses.Text, "name", FormControlKinds.Field)]
    [DataRow(FormControlClasses.Text, "", FormControlKinds.Other)]
    [DataRow("{00000000-0000-0000-0000-000000000000}", null, FormControlKinds.Other)]
    public void Kind_ByClassThenBinding(string classId, string? field, string expected)
    {
        Assert.AreEqual(expected, FormControlClasses.Kind(classId, field));
    }

    [TestMethod]
    public void Parse_AcceptsASystemFormOrAFormsDocument()
    {
        var form = FormDocument.Parse("<forms><systemform><formid>x</formid><form><tabs /></form></systemform></forms>");

        Assert.AreEqual("systemform", form.Root.Parent!.Name.LocalName);
        Assert.AreEqual(0, form.Tabs.Count);
        Assert.IsNull(form.Header);
        Assert.IsNull(form.Footer);
        Assert.AreEqual("customizing.form.rootInvalid", Assert.ThrowsExactly<D365Exception>(() => FormDocument.Parse("<forms />")).ErrorCode);
        Assert.AreEqual("customizing.form.xmlInvalid", Assert.ThrowsExactly<D365Exception>(() => FormDocument.Parse("<form>")).ErrorCode);
    }

    [TestMethod]
    public void Attributes_HaveTheDesignerDefaults()
    {
        var form = FormDocument.Parse("<form><tabs><tab><columns><column><sections><section><rows><row><cell colspan=\"x\" visible=\"0\" showlabel=\"FALSE\"><control /></cell><cell rowspan=\"0\" userspacer=\"1\" /></row></rows></section></sections></column></columns></tab></tabs></form>");
        var tab = form.Tabs.Single();
        var section = tab.Sections.Single();
        var cells = section.Cells.ToList();

        Assert.AreEqual((string.Empty, string.Empty, true, true, true, "100%"), (tab.Name, tab.Id, tab.Visible, tab.Expanded, tab.ShowLabel, tab.Columns[0].Width));
        Assert.AreEqual((string.Empty, string.Empty, "1", (string?)null, true, true), (section.Name, section.Id, section.DeclaredColumns, section.LabelPosition, section.Visible, section.ShowLabel));
        Assert.AreEqual((1, 1, false, false, string.Empty, string.Empty, (string?)null, false), (cells[0].ColSpan, cells[0].RowSpan, cells[0].Visible, cells[0].ShowLabel, cells[0].Id, cells[0].Control!.Id, cells[0].Control!.UniqueId, cells[0].Control!.Disabled));
        Assert.AreEqual(("(empty)", false), (cells[0].Name, cells[0].IsEmpty));
        Assert.AreEqual((1, true, "(spacer)", false), (cells[1].RowSpan, cells[1].IsSpacer, cells[1].Name, cells[1].IsEmpty));
        Assert.IsNull(cells[0].Control!.Parameter("ViewId"));
        Assert.AreEqual(0, tab.Labels.Count);
        Assert.AreEqual(string.Empty, FormLabels.Pick(tab.Labels, 1033));
        Assert.AreEqual("B", FormLabels.Pick(new Dictionary<int, string> { [1031] = "B", [1036] = "C" }, 1033));
        Assert.AreEqual("C", FormLabels.Pick(new Dictionary<int, string> { [1031] = "B", [1036] = "C" }, 1036));
    }

    [TestMethod]
    public void Find_ByNameIdOrBinding()
    {
        var form = FormDocument.Parse(FormEditorTests.Form);

        Assert.AreEqual("main", form.FindSection("22222222-0000-0000-0000-000000000001")!.Value.Section.Name);
        Assert.AreEqual("main", form.FindSection("{22222222-0000-0000-0000-000000000001}")!.Value.Section.Name);
        Assert.AreEqual("header", form.FindSection("HEADER")!.Value.Section.Name);
        Assert.IsNull(form.FindSection("footer"));
        Assert.AreEqual("details", form.FindTab("{11111111-0000-0000-0000-000000000002}")!.Name);
        Assert.AreEqual("header_size", form.FindControl("size")!.Cell.Name);
        Assert.AreEqual("header", form.FindControl("size")!.Section.Name);
        Assert.IsNull(form.FindControl("size")!.Tab);
        Assert.AreEqual("general", form.FindControl("Name")!.Tab!.Name);

        // ownerid is bound twice, so the binding alone does not name one control.
        Assert.AreEqual("ownerid", form.FindControl("ownerid")!.Cell.Name);
        Assert.IsNull(FormDocument.Parse(FormEditorTests.Form.Replace("id=\"ownerid\"", "id=\"owner\"", StringComparison.Ordinal)).FindControl("ownerid"));
        Assert.AreEqual(3, form.Grids().Count(grid => grid.Tab is null) + 2);
    }

    [TestMethod]
    public void Labels_AreMergedPerLanguage()
    {
        var element = XElement.Parse("<cell><labels><label description=\"A\" languagecode=\"1033\" /><label description=\"B\" languagecode=\"1031\" /></labels></cell>");

        FormLabels.Write(element, new Dictionary<int, string> { [1031] = "C", [1036] = "D" });
        FormLabels.Write(element, new Dictionary<int, string>());

        CollectionAssert.AreEqual(new[] { "1031=C", "1033=A", "1036=D" }, FormLabels.Read(element).Select(pair => pair.Key + "=" + pair.Value).ToArray());
        Assert.AreEqual(3, element.Element("labels")!.Elements("label").Count());
        var created = new XElement("section");
        FormLabels.Write(created, new Dictionary<int, string> { [1033] = "X" });
        Assert.AreEqual("<section><labels><label description=\"X\" languagecode=\"1033\" /></labels></section>", created.ToString(SaveOptions.DisableFormatting));
    }

    [TestMethod]
    public void Checks_ReportDuplicatesDroppedCellsAndColumns()
    {
        var form = FormLayoutTests.Probe("e");
        var columns = new Dictionary<string, FormColumn>(StringComparer.OrdinalIgnoreCase)
        {
            ["dtm5_notes"] = Column("dtm5_notes", "Memo"),
            ["dtm5_code"] = Column("dtm5_code", "String", valid: false),
        };
        var duplicate = new XElement(form.FindControl("dtm5_notes")!.Cell.Element);
        form.FindControl("dtm5_code")!.Cell.Element.AddAfterSelf(duplicate);
        form.FindTab("TabA")!.Element.AddAfterSelf(new XElement(form.FindTab("TabA")!.Element));

        var problems = FormChecks.Check(form, "dtm5_ribbontest", columns);
        var texts = problems.Select(problem => problem.ErrorCode + " " + string.Join(",", problem.Arguments.Select(argument => argument.Value))).ToList();

        CollectionAssert.Contains(texts, "customizing.form.duplicateId control id,dtm5_notes");
        CollectionAssert.Contains(texts, "customizing.form.duplicateId cell id,{618dc68a-7aee-4041-9fd1-0ec3ba959f2c}");
        CollectionAssert.Contains(texts, "customizing.form.duplicateId section name,S1");
        CollectionAssert.Contains(texts, "customizing.form.duplicateId tab name,TabA");
        CollectionAssert.Contains(texts, "customizing.form.cellDropped createdon,S6");
        CollectionAssert.Contains(texts, "customizing.form.columnNotForForm dtm5_code,String");
        CollectionAssert.Contains(texts, "customizing.form.columnUnknown dtm5_ribbontest,dtm5_rate");
        Assert.IsFalse(texts.Any(text => text.Contains("dtm5_notes", StringComparison.Ordinal) && text.Contains("column", StringComparison.Ordinal) && !text.Contains("control id", StringComparison.Ordinal)));
        Assert.IsFalse(texts.Any(text => text.Contains("header_", StringComparison.Ordinal) && text.Contains("Unknown", StringComparison.Ordinal)));
        Assert.AreEqual(problems.Count - texts.Count(text => text.Contains("columnUnknown", StringComparison.Ordinal) || text.Contains("NotForForm", StringComparison.Ordinal)), FormChecks.Check(form, "t", null).Count);
    }

    [TestMethod]
    public void Checks_OfAGoodForm_AreEmpty()
    {
        Assert.AreEqual(0, FormChecks.Check(FormLayoutTests.Probe("a"), "t", null).Count);
        FormChecks.EnsureUniqueIds(FormLayoutTests.Probe("a"));
    }

    [TestMethod]
    public void RepositoryForms_ReadFindAndLoad()
    {
        using var temp = new TempDirectory();
        var system = "<forms><systemform><formid>{4f439e9b-4a28-4588-bcbf-4c6a853db90f}</formid><form><tabs /></form><LocalizedNames><LocalizedName description=\"Information\" languagecode=\"1033\" /><LocalizedName description=\"Informationen\" languagecode=\"1031\" /><LocalizedName languagecode=\"1036\" /></LocalizedNames></systemform></forms>";
        temp.WriteText("s/Entities/Dtm5_RibbonTest/formxml/main/b.xml", system, bom: true);
        temp.WriteText("s/Entities/Dtm5_RibbonTest/formxml/card/a.xml", "<forms><systemform><formid>bad</formid><form /></systemform></forms>");
        temp.WriteText("s/Entities/Dtm5_RibbonTest/formxml/main/c.xml", "<forms><systemform><formid>{5f439e9b-4a28-4588-bcbf-4c6a853db90f}</formid><form /></systemform></forms>");
        temp.WriteText("s/Entities/Dtm5_RibbonTest/formxml/main/notes.txt", "not a form");
        temp.WriteText("s/Entities/Other/FormXml/main/c.xml", system);

        var forms = RepositoryForms.Read(temp.Combine("s"), "dtm5_ribbontest");

        CollectionAssert.AreEqual(new[] { "card", "main", "main" }, forms.Select(form => form.Type).ToArray());
        Assert.AreEqual(Guid.Parse("5f439e9b-4a28-4588-bcbf-4c6a853db90f"), forms[2].Id);
        Assert.AreEqual(string.Empty, forms[1].Names[1036]);
        Assert.AreEqual((Guid.Empty, 0), (forms[0].Id, forms[0].Names.Count));
        Assert.AreEqual("Informationen", forms[1].Names[1031]);
        Assert.AreSame(forms[1], RepositoryForms.Find(forms, "4f439e9b-4a28-4588-bcbf-4c6a853db90f"));
        Assert.AreSame(forms[1], RepositoryForms.Find(forms, "informationen"));
        Assert.AreEqual(Path.Combine(temp.Combine("s"), "Entities", "Dtm5_RibbonTest", "formxml", "main", "b.xml"), forms[1].Path);
        Assert.AreEqual("customizing.repository.formNotFound", Assert.ThrowsExactly<D365Exception>(() => RepositoryForms.Find(forms, "nope")).ErrorCode);
        Assert.AreEqual("customizing.repository.formNotFound", Assert.ThrowsExactly<D365Exception>(() => RepositoryForms.Find(forms, Guid.NewGuid().ToString())).ErrorCode);
        Assert.AreEqual("customizing.repository.formsNotFound", Assert.ThrowsExactly<D365Exception>(() => RepositoryForms.Read(temp.Combine("s"), "missing")).ErrorCode);
        Assert.AreEqual("customizing.repository.formsNotFound", Assert.ThrowsExactly<D365Exception>(() => RepositoryForms.Read(temp.Combine("s/Entities/Other"), "x")).ErrorCode);
        Assert.AreEqual("solution.folder.notFound", Assert.ThrowsExactly<D365Exception>(() => RepositoryForms.Read(temp.Combine("none"), "x")).ErrorCode);
    }

    [TestMethod]
    public void RepositoryForms_WithoutAFormXmlFolder()
    {
        using var temp = new TempDirectory();
        temp.WriteText("s/Entities/t/Entity.xml", "<Entity />");

        Assert.AreEqual("customizing.repository.formsNotFound", Assert.ThrowsExactly<D365Exception>(() => RepositoryForms.Read(temp.Combine("s"), "t")).ErrorCode);
    }

    [TestMethod]
    public void Map_MarksKindsRequiredReadOnlyAndLongNames()
    {
        var form = FormDocument.Parse(FormEditorTests.Form);
        FormEditor.Apply(
            form,
            [
                new AddSubgridOperation("Contacts", "contact", Guid.Empty, null, 4, new Dictionary<int, string>(), new FormPlacement { Section = "extra" }),
                new SetControlOperation("createdon") { Disabled = true },
                new AddFieldOperation("a_very_long_column_name_that_does_not_fit", FormControlClasses.Text, new Dictionary<int, string>(), new FormPlacement { Section = "side" }),
                new AddSpacerOperation(new FormPlacement { Section = "side" }),
            ],
            FormEditorTests.Options());

        var map = FormMap.Render(form, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "createdon" });
        var section = string.Join("\n", FormMap.Section(form.FindSection("extra")!.Value.Section, new HashSet<string>()));

        StringAssert.Contains(map, "| createdon* (ro)        |", StringComparison.Ordinal);
        StringAssert.Contains(map, "| [subgrid] Contacts     |", StringComparison.Ordinal);
        StringAssert.Contains(map, "| a_very_long_column_n.. |", StringComparison.Ordinal);
        StringAssert.Contains(map, "| spacer_1               |", StringComparison.Ordinal);
        StringAssert.Contains(map, "Tab \"Details\" (details) [100%]", StringComparison.Ordinal);
        StringAssert.Contains(map, "Header: header_size | header_ownerid", StringComparison.Ordinal);
        StringAssert.StartsWith(section, "Section \"Extra\" (extra), columns layout, 1 column\n", StringComparison.Ordinal);
        StringAssert.Contains(section, "| createdon (ro)         |", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Map_ShowsHiddenSectionsTabsAndFooters()
    {
        var form = FormDocument.Parse(FormEditorTests.Form.Replace("<header ", "<footer><rows><row><cell id=\"f\"><control id=\"footer_name\" datafieldname=\"name\" classid=\"" + FormControlClasses.Text + "\" /></cell></row></rows></footer><header ", StringComparison.Ordinal));
        FormEditor.Apply(form, [new UpdateSectionOperation("side") { Visible = false }, new UpdateTabOperation("details") { Visible = false }], FormEditorTests.Options());

        var map = FormMap.Render(form, new HashSet<string>());

        StringAssert.Contains(map, "Section \"Side\" (side), columns layout, 1 column (hidden)", StringComparison.Ordinal);
        StringAssert.Contains(map, "Tab \"Details\" (details) [100%] (hidden)", StringComparison.Ordinal);
        StringAssert.EndsWith(map, "Footer: footer_name", StringComparison.Ordinal);
        StringAssert.Contains(FormMap.Render(form, new HashSet<string>(), 1031), "Tab \"Details DE\" (details)", StringComparison.Ordinal);
    }
}
