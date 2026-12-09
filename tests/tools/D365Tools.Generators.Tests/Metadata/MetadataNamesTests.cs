// SPDX-License-Identifier: AGPL-3.0-only

using D365Tools.Generators.Metadata;
using D365Tools.Generators.Metadata.Rules;
using D365Tools.Generators.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Generators.Tests.Metadata;

[TestClass]
public sealed class MetadataNamesTests
{
    [TestMethod]
    [DataRow("a", true)]
    [DataRow("account", true)]
    [DataRow("acme_project2", true)]
    [DataRow("", false)]
    [DataRow("Account", false)]
    [DataRow("accounT", false)]
    [DataRow("1account", false)]
    [DataRow("_account", false)]
    [DataRow("acme-project", false)]
    [DataRow("account\n", false)]
    [DataRow(" account", false)]
    [DataRow("x account", false)]
    [DataRow("account x", false)]
    public void IsLogicalName_AcceptsLowerCaseIdentifiersOnly(string name, bool expected)
    {
        Assert.AreEqual(expected, MetadataNames.IsLogicalName(name));
    }

    [TestMethod]
    [DataRow("A", true)]
    [DataRow("z", true)]
    [DataRow("acme_Project2", true)]
    [DataRow("AccountZ", true)]
    [DataRow("", false)]
    [DataRow("1Account", false)]
    [DataRow("_Account", false)]
    [DataRow("acme-Project", false)]
    [DataRow("Account\n", false)]
    [DataRow(" Account", false)]
    [DataRow("x Account", false)]
    [DataRow("Account x", false)]
    [DataRow("Köln", false)]
    public void IsSchemaName_AcceptsAsciiIdentifiersOnly(string name, bool expected)
    {
        Assert.AreEqual(expected, MetadataNames.IsSchemaName(name));
    }

    [TestMethod]
    public void Label_PrefersTheRequestedLanguage_ThenTheLowestLcid()
    {
        var labels = Snapshots.Labels((1036, "Compte"), (1031, "Firma"), (1033, "Account"));

        Assert.AreEqual("Account", MetadataNames.Label(labels, 1033));
        Assert.AreEqual("Compte", MetadataNames.Label(labels, 1036));
        Assert.AreEqual("Firma", MetadataNames.Label(labels, 1040));
        Assert.IsNull(MetadataNames.Label(Snapshots.Labels(), 1033));
    }

    [TestMethod]
    public void Json_ReturnsTheNameUsedInSnapshotFiles()
    {
        Assert.AreEqual("string", MetadataNames.Json(AttributeType.Text));
        Assert.AreEqual("multiSelect", MetadataNames.Json(AttributeType.MultiSelect));
        Assert.AreEqual("guid", MetadataNames.Json(CustomApiFieldType.UniqueIdentifier));
        Assert.AreEqual("applicationRequired", MetadataNames.Json(RequiredLevel.ApplicationRequired));
    }

    [TestMethod]
    [DataRow(AttributeType.Lookup, true, false)]
    [DataRow(AttributeType.Customer, true, false)]
    [DataRow(AttributeType.Owner, true, false)]
    [DataRow(AttributeType.Picklist, false, true)]
    [DataRow(AttributeType.State, false, true)]
    [DataRow(AttributeType.Status, false, true)]
    [DataRow(AttributeType.MultiSelect, false, true)]
    [DataRow(AttributeType.Text, false, false)]
    [DataRow(AttributeType.UniqueIdentifier, false, false)]
    public void AttributeKinds_GroupLookupsAndChoices(AttributeType type, bool lookup, bool choice)
    {
        Assert.AreEqual(lookup, AttributeKinds.IsLookup(type));
        Assert.AreEqual(choice, AttributeKinds.IsChoice(type));
    }
}
