// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Metadata;
using D365Tools.Mcp.Tests.TestSupport;
using D365Tools.Mcp.Tools;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Mcp.Tests.Metadata;

[TestClass]
public sealed class SnapshotMetadataSourceTests
{
    private static readonly IDataverseReader Reader = Substitute.For<IDataverseReader>();

    private static SnapshotMetadataSource Source() => new(Fixtures.SnapshotFolder);

    [TestMethod]
    public async Task LoadIndex_ReadsEveryTableFile_WithoutRoundtrips()
    {
        var reader = Substitute.For<IDataverseReader>();

        var load = await Source().LoadIndexAsync(reader, null, CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "account", "acme_project", "contact" }, load.Index.Tables.Select(table => table.Name).ToArray());
        Assert.IsNull(load.Index.VersionStamp);
        Assert.IsNull(load.ChangedTables);
        Assert.AreEqual(0, reader.ReceivedCalls().Count());
        Assert.AreSame(load.Index.Table("account"), load.Index.Table("ACCOUNT"));
        Assert.IsNull(load.Index.Table("lead"));
    }

    [TestMethod]
    public async Task LoadTable_MapsTheCompactModel()
    {
        var account = await Source().LoadTableAsync(Reader, "Account", CancellationToken.None);

        Assert.AreEqual(("account", "Account", "accounts", "accountid", "name"), (account.Name, account.DisplayName, account.EntitySet, account.PrimaryId, account.PrimaryName));
        Assert.AreEqual("accountid", account.Columns[0].Name);
        CollectionAssert.AreEqual(account.Columns.Select(column => column.Name).Order(StringComparer.Ordinal).ToArray(), account.Columns.Select(column => column.Name).ToArray());
        var name = account.Column("NAME")!;
        Assert.AreEqual(("string", "Account Name", "applicationRequired", false), (name.Type, name.DisplayName, name.Required, name.ReadOnly));
        Assert.IsNull(account.Column("accountnumber")!.Required);
        Assert.IsTrue(account.Column("createdon")!.ReadOnly);
        Assert.IsFalse(account.Column("statecode")!.ReadOnly);
        Assert.IsFalse(account.Column("accountid")!.ReadOnly);
        Assert.AreEqual((true, false), (account.Column("statecode")!.NoCreate, account.Column("statecode")!.NoUpdate));
        Assert.AreEqual((false, true), (account.Column("accountid")!.NoCreate, account.Column("accountid")!.NoUpdate));
        Assert.AreEqual((false, false), (name.NoCreate, name.NoUpdate));
        CollectionAssert.AreEqual(new[] { "contact" }, account.Column("primarycontactid")!.Targets!.ToArray());
        Assert.AreEqual(new ChoiceOption(6, "Consulting"), account.Column("industrycode")!.Options![2]);
        var priority = account.Column("acme_priority")!;
        Assert.AreEqual("acme_priority", priority.OptionSet);
        Assert.AreEqual(new ChoiceOption(100000002, "High"), priority.Options![2]);
        Assert.IsNull(account.Column("revenue")!.Options);
        Assert.AreEqual(3, account.Relationships.Count);
        Assert.AreEqual(new RelationshipInfo("contact_customer_accounts", "oneToMany", "contact", "parentcustomerid"), account.Relationships[0]);
        Assert.AreEqual(new RelationshipInfo("account_primary_contact", "manyToOne", "contact", "primarycontactid"), account.Relationships[2]);
    }

    [TestMethod]
    public async Task LoadTable_KeysManyToManyAndUnknownGlobalChoice()
    {
        var project = await Source().LoadTableAsync(Reader, "acme_project", CancellationToken.None);
        var contact = await Source().LoadTableAsync(Reader, "contact", CancellationToken.None);

        Assert.AreEqual("acme_projectnumber", project.Keys[0].Name);
        CollectionAssert.AreEqual(new[] { "acme_accountid", "acme_number" }, project.Keys[1].Columns.ToArray());
        Assert.AreEqual(new RelationshipInfo("acme_project_contact", "manyToMany", "acme_project", null), contact.Relationships[^1]);
        Assert.AreEqual("Kick-off <Meeting> & Workshop", project.Column("acme_kickoff")!.DisplayName);
        Assert.AreEqual(4, project.Column("acme_tags")!.Options!.Count);
    }

    [TestMethod]
    public async Task LoadChoiceSet_FindsGlobalChoicesIgnoringCase()
    {
        var choice = await Source().LoadChoiceSetAsync(Reader, "ACME_PRIORITY", CancellationToken.None);

        Assert.AreEqual(("acme_priority", "Priority", 3), (choice!.Name, choice.DisplayName, choice.Options.Count));
        Assert.IsNull(await Source().LoadChoiceSetAsync(Reader, "missing", CancellationToken.None));
    }

    [TestMethod]
    public async Task Load_MissingOrInvalidFiles_AreSnapshotErrors()
    {
        var folder = Directory.CreateTempSubdirectory("d365tools-mcp-snapshot-");
        try
        {
            var source = new SnapshotMetadataSource(folder.FullName);
            Assert.AreEqual("mcp.metadata.snapshotInvalid", (await Assert.ThrowsExactlyAsync<D365Exception>(() => source.LoadIndexAsync(Reader, null, CancellationToken.None))).ErrorCode);

            var tables = folder.CreateSubdirectory("tables");
            await File.WriteAllTextAsync(Path.Combine(tables.FullName, "notes.txt"), "not a table");
            Assert.AreEqual(0, (await source.LoadIndexAsync(Reader, null, CancellationToken.None)).Index.Tables.Count);
            Assert.IsNull(await source.LoadChoiceSetAsync(Reader, "acme_priority", CancellationToken.None));

            await File.WriteAllTextAsync(Path.Combine(tables.FullName, "broken.json"), "{");
            await AssertSnapshotError(() => source.LoadIndexAsync(Reader, null, CancellationToken.None), "broken.json");
            await AssertSnapshotError(() => source.LoadTableAsync(Reader, "missing", CancellationToken.None), "missing.json");

            File.Copy(Path.Combine(Fixtures.SnapshotFolder, "optionsets.json"), Path.Combine(tables.FullName, "wrongkind.json"));
            await AssertSnapshotError(() => source.LoadTableAsync(Reader, "wrongkind", CancellationToken.None), "wrongkind.json");

            var contact = await File.ReadAllTextAsync(Path.Combine(Fixtures.SnapshotFolder, "tables", "contact.json"));
            foreach (var unsupported in new[] { 0, 3 })
            {
                await File.WriteAllTextAsync(Path.Combine(tables.FullName, "contact.json"), WithFormatVersion(contact, unsupported));
                await AssertSnapshotError(() => source.LoadTableAsync(Reader, "contact", CancellationToken.None), "contact.json");
            }

            await File.WriteAllTextAsync(Path.Combine(tables.FullName, "contact.json"), WithFormatVersion(contact, 2));
            Assert.AreEqual("contact", (await source.LoadTableAsync(Reader, "contact", CancellationToken.None)).Name);

            await File.WriteAllTextAsync(Path.Combine(tables.FullName, "null.json"), "null");
            await AssertSnapshotError(() => source.LoadTableAsync(Reader, "null", CancellationToken.None), "null.json");
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Constructor_RejectsNull() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => new SnapshotMetadataSource(null!));

    private static string WithFormatVersion(string json, int version) =>
        json.Replace("\"formatVersion\": 1", $"\"formatVersion\": {version}", StringComparison.Ordinal);

    private static async Task AssertSnapshotError(Func<Task> load, string file)
    {
        var error = await Assert.ThrowsExactlyAsync<D365Exception>(load);
        Assert.AreEqual("mcp.metadata.snapshotInvalid", error.ErrorCode);
        Assert.IsTrue(error.Error.Arguments.TryGetValue("path", out var path));
        StringAssert.EndsWith((string)path!, file);
    }
}
