// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.Configuration;
using D365Tools.Generators.Diagnostics;
using D365Tools.Generators.Metadata;
using D365Tools.Generators.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Generators.Tests.Metadata;

[TestClass]
public sealed class SnapshotReaderTests
{
    private const string OptionSets =
        "{ \"formatVersion\": 1, \"kind\": \"optionSets\", \"optionSets\": [" +
        "{ \"name\": \"b_set\", \"displayName\": {}, \"options\": [{ \"value\": 1, \"labels\": { \"1033\": \"One\" } }] }," +
        "{ \"name\": \"a_set\", \"displayName\": { \"1031\": \"A\" }, \"options\": [{ \"value\": 2, \"labels\": {} }] }] }";

    private static string Table(string name, string extra = "") =>
        "{ \"$schema\": \"s.json\", \"formatVersion\": 1, \"kind\": \"table\", \"logicalName\": \"" + name + "\", \"schemaName\": \"" + name + "\", " +
        "\"entitySetName\": \"" + name + "s\", \"primaryIdAttribute\": \"" + name + "id\", \"ownershipType\": \"organizationOwned\", " +
        "\"displayName\": { \"1033\": \"Label\" }, \"displayCollectionName\": {}, \"attributes\": [{ \"logicalName\": \"" + name + "id\", " +
        "\"schemaName\": \"Id\", \"type\": \"uniqueIdentifier\", \"requiredLevel\": \"systemRequired\", \"displayName\": {}, " +
        "\"isValidForCreate\": true, \"isValidForUpdate\": false, \"isValidForRead\": true, \"isCustom\": false }], " +
        "\"keys\": [], \"oneToMany\": [], \"manyToOne\": [], \"manyToMany\": []" + extra + " }";

    private static string Apis(params string[] names) =>
        "{ \"formatVersion\": 1, \"kind\": \"customApis\", \"customApis\": [" +
        string.Join(",", names.Select(name => "{ \"uniqueName\": \"" + name + "\", \"bindingType\": \"global\", \"isFunction\": false, " +
            "\"requestParameters\": [{ \"uniqueName\": \"P\", \"type\": \"stringArray\", \"isOptional\": true, \"table\": \"account\" }], \"responseProperties\": [] }")) + "] }";

    private static (MetadataSnapshot? Snapshot, string[] Problems) Read(InMemoryFileSystem fileSystem, string[] tables, params string[] customApis)
    {
        var diagnostics = new List<Diagnostic> { new("existing", "kept") };
        var config = new EarlyBoundConfig { Snapshot = "./data/metadata/", Tables = tables, CustomApis = customApis };
        var snapshot = new SnapshotReader(fileSystem).Read(InMemoryFileSystem.Root, config, diagnostics);
        Assert.AreEqual("existing", diagnostics[0].Code);
        Assert.AreEqual(diagnostics.Count > 1, snapshot is null, "A snapshot with problems must not be returned.");
        return (snapshot, diagnostics.Skip(1).Select(diagnostic => diagnostic.ToString()).ToArray());
    }

    [TestMethod]
    public void Read_ConfiguredTablesOnly_SortedByLogicalName()
    {
        var fileSystem = new InMemoryFileSystem()
            .With("data/metadata/tables/contact.json", Table("contact"))
            .With("data/metadata/tables/account.json", Table("account", ", \"primaryNameAttribute\": \"accountid\", \"objectTypeCode\": 1"))
            .With("data/metadata/tables/ignored.json", "not even JSON");

        var (snapshot, problems) = Read(fileSystem, ["contact", "account"]);

        Assert.IsEmpty(problems);
        Assert.AreEqual("data/metadata", snapshot!.Folder);
        CollectionAssert.AreEqual(new[] { "account", "contact" }, snapshot.Tables.Select(table => table.LogicalName).ToArray());
        Assert.IsEmpty(snapshot.OptionSets);
        Assert.IsEmpty(snapshot.CustomApis);
        var account = snapshot.Tables[0];
        Assert.AreEqual("s.json", account.Schema);
        Assert.AreEqual(OwnershipType.OrganizationOwned, account.OwnershipType);
        Assert.AreEqual("accountid", account.PrimaryNameAttribute);
        Assert.AreEqual(1, account.ObjectTypeCode);
        Assert.AreEqual("Label", account.DisplayName[1033]);
        Assert.AreEqual(AttributeType.UniqueIdentifier, account.Attributes[0].Type);
        Assert.AreEqual(RequiredLevel.SystemRequired, account.Attributes[0].RequiredLevel);
        Assert.IsFalse(account.Attributes[0].IsValidForUpdate);
        Assert.IsNull(snapshot.Tables[1].PrimaryNameAttribute);
        Assert.IsNull(snapshot.Tables[1].ObjectTypeCode);
    }

    [TestMethod]
    public void Read_OptionSetsAndConfiguredCustomApis_SortedByName()
    {
        var fileSystem = new InMemoryFileSystem()
            .With("data/metadata/tables/account.json", Table("account"))
            .With("data/metadata/optionsets.json", OptionSets)
            .With("data/metadata/customapis.json", Apis("acme_C", "acme_B", "acme_A"));

        var (snapshot, problems) = Read(fileSystem, ["account"], "acme_C", "acme_A");

        Assert.IsEmpty(problems);
        CollectionAssert.AreEqual(new[] { "a_set", "b_set" }, snapshot!.OptionSets.Select(optionSet => optionSet.Name).ToArray());
        Assert.AreEqual("A", snapshot.OptionSets[0].DisplayName[1031]);
        Assert.AreEqual("One", snapshot.OptionSets[1].Options[0].Labels[1033]);
        CollectionAssert.AreEqual(new[] { "acme_A", "acme_C" }, snapshot.CustomApis.Select(api => api.UniqueName).ToArray());
        var parameter = snapshot.CustomApis[0].RequestParameters[0];
        Assert.AreEqual(CustomApiFieldType.StringArray, parameter.Type);
        Assert.IsTrue(parameter.IsOptional);
        Assert.AreEqual("account", parameter.Table);
    }

    [TestMethod]
    public void Read_ConfiguredCustomApiMissingFromFile_IsReported()
    {
        var fileSystem = new InMemoryFileSystem()
            .With("data/metadata/tables/account.json", Table("account"))
            .With("data/metadata/customapis.json", Apis("acme_A"));

        var (_, problems) = Read(fileSystem, ["account"], "acme_A", "acme_a", "acme_B");

        CollectionAssert.AreEqual(
            new[]
            {
                "data/metadata/customapis.json: error generator.metadata.unknownReference: The snapshot has no custom API \"acme_a\", which the configuration lists.",
                "data/metadata/customapis.json: error generator.metadata.unknownReference: The snapshot has no custom API \"acme_B\", which the configuration lists.",
            },
            problems);
    }

    [TestMethod]
    public void Read_ConfiguredCustomApiWithoutFile_IsReported()
    {
        var fileSystem = new InMemoryFileSystem().With("data/metadata/tables/account.json", Table("account"));

        var (_, problems) = Read(fileSystem, ["account"], "acme_A");

        CollectionAssert.AreEqual(
            new[] { "data/metadata/customapis.json: error generator.metadata.unknownReference: The snapshot has no custom API \"acme_A\", which the configuration lists." },
            problems);
    }

    [TestMethod]
    public void Read_UnreadableCustomApiFile_ReportsTheFileProblemOnly()
    {
        var fileSystem = new InMemoryFileSystem()
            .With("data/metadata/tables/account.json", Table("account"))
            .With("data/metadata/customapis.json", "[]");

        var (_, problems) = Read(fileSystem, ["account"], "acme_A");

        Assert.HasCount(1, problems);
        StringAssert.StartsWith(problems[0], "data/metadata/customapis.json: error generator.metadata.invalidJson: ", System.StringComparison.Ordinal);
    }

    [TestMethod]
    public void Read_EnumValuesAsNumbers_AreRejected()
    {
        var fileSystem = new InMemoryFileSystem()
            .With("data/metadata/tables/account.json", Table("account").Replace("\"organizationOwned\"", "2", System.StringComparison.Ordinal));

        var (_, problems) = Read(fileSystem, ["account"]);

        Assert.HasCount(1, problems);
        StringAssert.Contains(problems[0], "generator.metadata.invalidJson", System.StringComparison.Ordinal);
    }

    [TestMethod]
    public void Read_NullForRequiredValue_IsRejected()
    {
        var fileSystem = new InMemoryFileSystem()
            .With("data/metadata/tables/account.json", Table("account").Replace("\"keys\": []", "\"keys\": null", System.StringComparison.Ordinal));

        var (_, problems) = Read(fileSystem, ["account"]);

        Assert.HasCount(1, problems);
        StringAssert.Contains(problems[0], "generator.metadata.invalidJson", System.StringComparison.Ordinal);
    }

    [TestMethod]
    public void Read_SemanticProblems_AreReportedOnlyWhenAllFilesCouldBeRead()
    {
        var broken = Table("account").Replace("\"primaryIdAttribute\": \"accountid\"", "\"primaryIdAttribute\": \"nope\"", System.StringComparison.Ordinal);
        var fileSystem = new InMemoryFileSystem().With("data/metadata/tables/account.json", broken);

        var (_, withMissingFile) = Read(fileSystem, ["account", "contact"]);
        var (_, alone) = Read(fileSystem, ["account"]);

        CollectionAssert.AreEqual(
            new[] { "data/metadata/tables/contact.json: error generator.metadata.fileMissing: The snapshot has no file for the configured table \"contact\"." },
            withMissingFile);
        CollectionAssert.AreEqual(
            new[] { "data/metadata/tables/account.json: error generator.metadata.unknownReference: The primary id attribute \"nope\" must be an attribute of type uniqueIdentifier." },
            alone);
    }
}
