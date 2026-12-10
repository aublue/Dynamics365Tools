// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using D365Tools.ConfigData.Files;
using D365Tools.ConfigData.Schema;
using D365Tools.ConfigData.Tests.TestSupport;
using D365Tools.ConfigData.Values;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;

namespace D365Tools.ConfigData.Tests;

[TestClass]
public sealed class FileTests
{
    private static readonly ResolvedSchema Schema = SchemaLoader.Parse(Acme.Golden("data_schema.xml"), "s");

    private readonly ConfigDataService _data = new();

    private static D365Exception ReadFails(string text) => Assert.ThrowsExactly<D365Exception>(() => DataXml.Read(text, "data.xml", Schema));

    private static D365Exception ReadFails(Action<XDocument> change) => ReadFails(Edit.Golden(change));

    private static SchemaColumn Column(string table, string name) => Schema.Table(table)!.Column(name)!;

    [TestMethod]
    public void EmptyFiles_AndMissingSections_GiveNoRecords()
    {
        var data = DataXml.Read("""<entities><entity name="acme_region" /></entities>""", "data.xml", Schema);

        Assert.AreEqual(3, data.Count);
        Assert.IsTrue(data.Values.All(table => table.Records.Count == 0));
    }

    [TestMethod]
    [DataRow("<records />", "<records>")]
    [DataRow("<entities>", "")]
    public void FilesThatAreNoDataFile_AreRefused(string text, string detail)
    {
        var error = ReadFails(text);

        Assert.AreEqual("configdata.data.invalid", error.ErrorCode);
        Assert.AreEqual("data.xml", error.Arg("path"));
        Assert.IsTrue(detail.Length == 0 ? ((string)error.Arg("detail")!).Length > 0 : detail == (string?)error.Arg("detail"));
    }

    [TestMethod]
    public void UnknownTables_AreRefused()
    {
        var named = ReadFails("""<entities><entity name="acme_other" /></entities>""");
        var unnamed = ReadFails("""<entities><entity /></entities>""");

        Assert.AreEqual("configdata.data.tableUnknown", named.ErrorCode);
        Assert.AreEqual("acme_other", named.Arg("table"));
        Assert.AreEqual("data.xml", named.Arg("path"));
        Assert.AreEqual(string.Empty, unnamed.Arg("table"));
    }

    [TestMethod]
    public void UnknownFieldsAndRelationships_AreRefused()
    {
        var field = ReadFails(document => Edit.Set(document, Acme.North, "acme_other", "x"));
        var unnamed = ReadFails(document => Edit.Record(document, Acme.North).Add(new XElement("field", new XAttribute("value", "x"))));
        var relationship = ReadFails(document => document.Descendants("m2mrelationship").First().SetAttributeValue("m2mrelationshipname", "acme_other"));
        var nameless = ReadFails(document => document.Descendants("m2mrelationship").First().Attribute("m2mrelationshipname")!.Remove());

        Assert.AreEqual("configdata.data.columnUnknown", field.ErrorCode);
        Assert.AreEqual("acme_region", field.Arg("table"));
        Assert.AreEqual("acme_other", field.Arg("column"));
        Assert.AreEqual("data.xml", field.Arg("path"));
        Assert.AreEqual(string.Empty, unnamed.Arg("column"));
        Assert.AreEqual("configdata.data.columnUnknown", relationship.ErrorCode);
        Assert.AreEqual("acme_other", relationship.Arg("column"));
        Assert.AreEqual(string.Empty, nameless.Arg("column"));
    }

    [TestMethod]
    [DataRow("acme_kind", "x", "acme_kind")]
    [DataRow("acme_big", "1.5", "acme_big")]
    [DataRow("acme_settingid", "20000000-0000-0000-0000-000000000002", "acme_settingid")]
    [DataRow("acme_settingid", "x", "acme_settingid")]
    [DataRow("acme_categoryid", "x", "acme_categoryid")]
    public void ValuesThatDoNotFit_AreRefused(string field, string value, string column)
    {
        var error = ReadFails(document => Edit.Set(document, Acme.First, field, value));

        Assert.AreEqual("configdata.data.invalidValue", error.ErrorCode);
        Assert.AreEqual("acme_setting", error.Arg("table"));
        Assert.AreEqual(column, error.Arg("column"));
        Assert.AreEqual(Acme.First.ToString(), error.Arg("row"));
    }

    [TestMethod]
    public void LookupTargets_MustFitTheField()
    {
        var missing = ReadFails(document => Edit.Field(document, Acme.First, "acme_teamid")!.Attribute("lookupentity")!.Remove());
        var wrong = ReadFails(document => Edit.Field(document, Acme.First, "acme_teamid")!.SetAttributeValue("lookupentity", "systemuser"));
        var plain = ReadFails(document => Edit.Field(document, Acme.First, "acme_name")!.SetAttributeValue("lookupentity", "team"));
        var empty = ReadFails(document => Edit.Field(document, Acme.First, "acme_name")!.Attribute("value")!.Remove());

        Assert.AreEqual("acme_teamid", missing.Arg("column"));
        Assert.AreEqual("acme_teamid", wrong.Arg("column"));
        Assert.AreEqual("acme_name", plain.Arg("column"));
        Assert.AreEqual("acme_name", empty.Arg("column"));
        Assert.IsTrue(new[] { missing, wrong, plain, empty }.All(error => error.ErrorCode == "configdata.data.invalidValue"));
    }

    [TestMethod]
    public void RecordIds_MustBeGuids_AndUnique()
    {
        var invalid = ReadFails(document => Edit.Record(document, Acme.North).SetAttributeValue("id", "x"));
        var missing = ReadFails(document => Edit.Record(document, Acme.North).Attribute("id")!.Remove());
        var duplicate = ReadFails(document => Edit.Record(document, Acme.North).AddAfterSelf(new XElement(Edit.Record(document, Acme.North))));

        Assert.AreEqual("configdata.data.invalidValue", invalid.ErrorCode);
        Assert.AreEqual("id", invalid.Arg("column"));
        Assert.AreEqual("x", invalid.Arg("row"));
        Assert.AreEqual(string.Empty, missing.Arg("row"));
        Assert.AreEqual("configdata.data.duplicateRecord", duplicate.ErrorCode);
        Assert.AreEqual("acme_region", duplicate.Arg("table"));
        Assert.AreEqual(Acme.North.ToString(), duplicate.Arg("row"));
    }

    [TestMethod]
    public void AssociationIds_MustBeGuids()
    {
        var source = ReadFails(document => document.Descendants("m2mrelationship").First().SetAttributeValue("sourceid", "x"));
        var target = ReadFails(document => document.Descendants("targetid").First().Value = "y");
        var empty = DataXml.Read(Edit.Golden(document => document.Descendants("targetids").ToList().ForEach(element => element.Remove())), "d", Schema);

        Assert.AreEqual("configdata.data.invalidValue", source.ErrorCode);
        Assert.AreEqual("acme_setting_region", source.Arg("column"));
        Assert.AreEqual("x", source.Arg("row"));
        Assert.AreEqual("y", target.Arg("row"));
        Assert.AreEqual(0, empty["acme_setting"].Associations["acme_setting_region"].Count);
    }

    [TestMethod]
    public void Writing_EscapesTextAndOmitsEmptyLookupNames()
    {
        var data = DataXml.Read(Acme.Golden("data.xml"), "d", Schema);
        var record = data["acme_region"].Records[Acme.South];
        data["acme_region"].Records[Acme.South] = record with { Fields = new System.Collections.Generic.Dictionary<string, CmtValue>(StringComparer.Ordinal) { ["acme_name"] = new("a<b>&\"c\"\r\n\td") } };

        var text = DataXml.Write(Schema, data);

        StringAssert.Contains(text, "value=\"a&lt;b&gt;&amp;&quot;c&quot;&#xD;&#xA;&#x9;d\"");
        Assert.AreEqual("a<b>&\"c\"\r\n\td", DataXml.Read(text, "d", Schema)["acme_region"].Records[Acme.South].Fields["acme_name"].Value);
        Assert.IsFalse(text.Contains('\r', StringComparison.Ordinal));
        Assert.IsFalse(text.StartsWith('﻿'));
    }

    [TestMethod]
    public void Encoding_FollowsTheFileConventions()
    {
        Assert.IsNull(ValueCodec.Encode(null));
        Assert.AreEqual("x", ValueCodec.Encode("x")!.Value);
        Assert.AreEqual("-7", ValueCodec.Encode(-7)!.Value);
        Assert.AreEqual("12", ValueCodec.Encode(12.000m)!.Value);
        Assert.AreEqual("0.1", ValueCodec.Encode(0.1d)!.Value);
        Assert.AreEqual("[-1,-1]", ValueCodec.Encode(new OptionSetValueCollection())!.Value);
        Assert.AreEqual("2026-01-02T03:04:05.0000000Z", ValueCodec.Encode(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Unspecified))!.Value);
        var local = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Local);
        Assert.AreEqual(local.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture), ValueCodec.Encode(local)!.Value);
        var reference = ValueCodec.Encode(new EntityReference("team", Acme.Team))!;
        Assert.AreEqual(("team", (string?)null, "team:" + Acme.Team), (reference.LookupEntity, reference.LookupName, reference.Comparable));
        Assert.AreEqual("x", new CmtValue("x").Comparable);
    }

    [TestMethod]
    [DataRow("acme_tags", "[1,2")]
    [DataRow("acme_tags", "1,2]")]
    [DataRow("acme_tags", "[")]
    [DataRow("acme_tags", "[a]")]
    [DataRow("acme_enabled", "yes")]
    [DataRow("acme_big", "99999999999999999999")]
    [DataRow("acme_changedon", "soon")]
    [DataRow("acme_externalid", "x")]
    public void Decoding_RefusesTextOfAnotherType(string column, string text)
    {
        Assert.IsFalse(ValueCodec.TryDecode(Column("acme_setting", column), text, out var value));
        Assert.IsNull(value);
    }

    [TestMethod]
    public void Decoding_GivesUtcDates()
    {
        Assert.IsTrue(ValueCodec.TryDecode(Column("acme_setting", "acme_changedon"), "2026-02-01T13:14:15.0000000Z", out var value));
        Assert.AreEqual(new DateTime(2026, 2, 1, 13, 14, 15, DateTimeKind.Utc), value);
        Assert.AreEqual(DateTimeKind.Utc, ((DateTime)value!).Kind);
        Assert.IsTrue(ValueCodec.TryDecode(Column("acme_setting", "acme_changedon"), "2026-02-01T13:14:15", out var plain));
        Assert.AreEqual(DateTimeKind.Utc, ((DateTime)plain!).Kind);
        Assert.AreEqual(13, ((DateTime)plain).Hour);
    }

    [TestMethod]
    public void Decoding_NormalizesValuesOfOtherTools()
    {
        Assert.AreEqual("[-1,-1]", ValueCodec.Normal(Column("acme_setting", "acme_tags"), new CmtValue("[]")));
        Assert.AreEqual("[-1,2,5,-1]", ValueCodec.Normal(Column("acme_setting", "acme_tags"), new CmtValue("[5,-1,2]")));
        Assert.AreEqual("2026-01-02T02:04:05.0000000Z", ValueCodec.Normal(Column("acme_setting", "acme_changedon"), new CmtValue("2026-01-02T03:04:05+01:00")));
        Assert.AreEqual("1.5", ValueCodec.Normal(Column("acme_setting", "acme_amount"), new CmtValue("1.50")));
        Assert.AreEqual("1E-05", ValueCodec.Normal(Column("acme_setting", "acme_factor"), new CmtValue("0.00001")));
        Assert.AreEqual("team:" + Acme.Team, ValueCodec.Normal(Column("acme_setting", "acme_teamid"), new CmtValue(Acme.Team.ToString().ToUpperInvariant(), "team")));
        Assert.AreEqual("1", ValueCodec.Normal(Column("acme_setting", "statuscode"), new CmtValue("01")));
        Assert.AreEqual("True", ValueCodec.Normal(Column("acme_setting", "acme_enabled"), new CmtValue("TRUE")));
    }

    [TestMethod]
    public async Task MissingFiles_AreNamed()
    {
        using var workspace = new Workspace();
        File.Delete(workspace.PathOf("data_schema.xml"));
        var schema = await Assert.ThrowsExactlyAsync<D365Exception>(() => _data.ExportAsync(Acme.Service(), workspace.Source, CancellationToken.None));
        using var empty = new Workspace();
        var data = await Assert.ThrowsExactlyAsync<D365Exception>(() => _data.DiffAsync(Acme.Service(), empty.Source, CancellationToken.None));
        var deletions = await Assert.ThrowsExactlyAsync<D365Exception>(() => _data.ExportAsync(Acme.Service(), empty.Source with { Deletions = empty.PathOf("gone.json") }, CancellationToken.None));

        Assert.AreEqual("configdata.schema.fileMissing", schema.ErrorCode);
        Assert.AreEqual(workspace.PathOf("data_schema.xml"), schema.Arg("path"));
        Assert.AreEqual("configdata.data.fileMissing", data.ErrorCode);
        Assert.AreEqual(empty.PathOf("data.xml"), data.Arg("path"));
        Assert.AreEqual("configdata.data.fileMissing", deletions.ErrorCode);
        Assert.AreEqual(empty.PathOf("gone.json"), deletions.Arg("path"));
    }

    [TestMethod]
    public async Task ASchemaAndADeletionListElsewhere_AreUsed()
    {
        using var workspace = Workspace.Golden();
        var other = Path.Combine(workspace.Root, "schema.xml");
        File.Move(workspace.PathOf("data_schema.xml"), other);
        var list = Path.Combine(workspace.Root, "list.json");
        File.WriteAllText(list, """{ "formatVersion": 1, "deletions": [{ "table": "acme_region", "id": "30000000-0000-0000-0000-000000000009", "action": "delete" }] }""");

        var diff = await _data.DiffAsync(Acme.Seeded(), workspace.Source with { Schema = other, Deletions = list }, CancellationToken.None);

        Assert.IsFalse(diff.HasDifferences);
    }

    [TestMethod]
    public async Task Zips_WithoutEntries_OrBroken_AreRefused()
    {
        using var workspace = Workspace.Golden();
        var noSchema = Path.Combine(workspace.Root, "no-schema.zip");
        var noData = Path.Combine(workspace.Root, "no-data.zip");
        var broken = Path.Combine(workspace.Root, "broken.zip");
        WriteZip(noSchema, ("data.xml", Acme.Golden("data.xml")));
        WriteZip(noData, ("data_schema.xml", Acme.Golden("data_schema.xml")));
        File.WriteAllText(broken, "not a zip");

        var schema = await Assert.ThrowsExactlyAsync<D365Exception>(() => _data.DiffAsync(Acme.Service(), new DataSource(noSchema), CancellationToken.None));
        var data = await Assert.ThrowsExactlyAsync<D365Exception>(() => _data.DiffAsync(Acme.Service(), new DataSource(noData), CancellationToken.None));
        var invalid = await Assert.ThrowsExactlyAsync<D365Exception>(() => _data.DiffAsync(Acme.Service(), new DataSource(broken), CancellationToken.None));
        var missing = await Assert.ThrowsExactlyAsync<D365Exception>(() => _data.DiffAsync(Acme.Service(), new DataSource(Path.Combine(workspace.Root, "gone.zip")), CancellationToken.None));

        Assert.AreEqual(("configdata.data.entryMissing", noSchema, "data_schema.xml"), (schema.ErrorCode, schema.Arg("path"), schema.Arg("entry")));
        Assert.AreEqual(("configdata.data.entryMissing", noData, "data.xml"), (data.ErrorCode, data.Arg("path"), data.Arg("entry")));
        Assert.AreEqual(("configdata.data.invalid", broken), (invalid.ErrorCode, invalid.Arg("path")));
        Assert.AreEqual("configdata.data.entryMissing", missing.ErrorCode);
        Assert.AreEqual(1, (await _data.ExportAsync(Acme.Seeded(), new DataSource(noData), CancellationToken.None)).Rows.Count(pair => pair.Key == "acme_region"));
    }

    [TestMethod]
    public void ZipEntries_WithAByteOrderMark_AreRead()
    {
        using var workspace = Workspace.Golden();
        var zip = Path.Combine(workspace.Root, "bom.zip");
        WriteZip(zip, ("data_schema.xml", "﻿" + Acme.Golden("data_schema.xml")), ("data.xml", "﻿" + Acme.Golden("data.xml")));

        var result = _data.Convert(new DataSource(zip), Path.Combine(workspace.Root, "out"));

        Assert.AreEqual(2, result.Rows["acme_region"]);
        Assert.IsFalse(File.ReadAllText(Path.Combine(workspace.Root, "out", "data.xml")).StartsWith('﻿'));
    }

    private static void WriteZip(string path, params (string Name, string Text)[] entries)
    {
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, text) in entries)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new System.Text.UTF8Encoding(false));
            writer.Write(text);
        }
    }
}
