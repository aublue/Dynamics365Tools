// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using D365Tools.Solutions.Customizing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Solutions.Tests.Customizing;

[TestClass]
public sealed class FormGuardTests
{
    private static readonly Dictionary<int, string> Texts = new() { [1033] = "x" };

    private static readonly FormPlacement Anywhere = new() { Section = "main" };

    public static IEnumerable<object[]> Operations =>
    [
        [new AddFieldOperation("c", FormControlClasses.Text, Texts, Anywhere)],
        [new AddSubgridOperation("g", "contact", Guid.Empty, null, 4, Texts, Anywhere)],
        [new AddSpacerOperation(Anywhere)],
        [new MoveControlOperation("c", Anywhere)],
        [new RemoveControlOperation("c", false)],
        [new SetControlOperation("c")],
        [new AddSectionOperation("s", "t", Texts, 1)],
        [new UpdateSectionOperation("s")],
        [new MoveSectionOperation("s", null)],
        [new RemoveSectionOperation("s", false)],
        [new AddTabOperation("t", Texts, [100])],
        [new UpdateTabOperation("t")],
        [new MoveTabOperation("t")],
        [new RemoveTabOperation("t", false)],
    ];

    [TestMethod]
    [DynamicData(nameof(Operations))]
    public void Operations_NeedASession(FormOperation operation) =>
        Assert.ThrowsExactly<ArgumentNullException>(() => operation.Apply(null!));

    [TestMethod]
    public void Operations_AreNamedAsTheToolsSpellThem()
    {
        CollectionAssert.AreEqual(
            new[] { "addField", "addSubgrid", "addSpacer", "moveControl", "removeControl", "setControl", "addSection", "updateSection", "moveSection", "removeSection", "addTab", "updateTab", "moveTab", "removeTab" },
            Operations.Select(operation => ((FormOperation)operation[0]).Name).ToArray());
    }

    [TestMethod]
    public void PublicEntryPoints_RejectNull()
    {
        var form = FormDocument.Parse("<form><tabs /></form>");
        var options = FormEditorTests.Options();
        var required = new HashSet<string>();

        Assert.ThrowsExactly<ArgumentNullException>(() => FormEditor.Apply(null!, [], options));
        Assert.ThrowsExactly<ArgumentNullException>(() => FormEditor.Apply(form, null!, options));
        Assert.ThrowsExactly<ArgumentNullException>(() => FormEditor.Apply(form, [], null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => FormChecks.Check(null!, "t", null));
        Assert.ThrowsExactly<ArgumentNullException>(() => FormControlClasses.For(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => FormLayout.Resolve(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => FormMap.Render(null!, required));
        Assert.ThrowsExactly<ArgumentNullException>(() => FormMap.Section(null!, required));
        Assert.ThrowsExactly<ArgumentNullException>(() => FormLabels.Read(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => FormLabels.Write(null!, Texts));
        Assert.ThrowsExactly<ArgumentNullException>(() => FormLabels.Write(new XElement("cell"), null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => FormLabels.Pick(null!, 1033));
        Assert.ThrowsExactly<ArgumentNullException>(() => RepositoryForms.Read("folder", null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => RepositoryForms.Find(null!, "x"));
    }
}
