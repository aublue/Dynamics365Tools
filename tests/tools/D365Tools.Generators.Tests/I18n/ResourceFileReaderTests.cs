// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.Diagnostics;
using D365Tools.Generators.I18n;
using D365Tools.Generators.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Generators.Tests.I18n;

[TestClass]
public sealed class ResourceFileReaderTests
{
    private static (LanguageResource? Resource, List<Diagnostic> Diagnostics) Read(string json)
    {
        var fileSystem = new InMemoryFileSystem().With("texts/de.json", json);
        var diagnostics = new List<Diagnostic>();
        var resource = new ResourceFileReader(fileSystem).Read(InMemoryFileSystem.Root, "texts/", "de", diagnostics);
        return (resource, diagnostics);
    }

    [TestMethod]
    public void Read_NestedObjects_AreFlattenedInDocumentOrder()
    {
        var (resource, diagnostics) = Read("{ \"b\": { \"x\": \"1\", \"y.z\": { \"w\": \"2\" } }, \"a.c\": \"3\", \"b.x\": \"4\", \"e\": {} }");

        Assert.IsEmpty(diagnostics);
        Assert.AreEqual("de", resource?.Language);
        Assert.AreEqual("texts/de.json", resource?.File);
        CollectionAssert.AreEqual(
            new[] { "b.x=1", "b.y.z.w=2", "a.c=3", "b.x=4" },
            resource!.Texts.Select(text => $"{text.Key}={text.Text}").ToArray());
    }

    [TestMethod]
    public void Read_Utf8ByteOrderMark_IsAccepted()
    {
        var (resource, diagnostics) = Read("\uFEFF{ \"a\": { \"b\": \"1\" } }");

        Assert.IsEmpty(diagnostics);
        Assert.AreEqual("a.b", resource?.Texts[0].Key);
    }

    [TestMethod]
    public void Read_MissingFile_ReportsFileMissing()
    {
        var diagnostics = new List<Diagnostic>();

        var resource = new ResourceFileReader(new InMemoryFileSystem()).Read(InMemoryFileSystem.Root, "i18n", "fr", diagnostics);

        Assert.IsNull(resource);
        Assert.AreEqual(
            "i18n/fr.json: error generator.i18n.fileMissing: The resource file for language \"fr\" does not exist.",
            diagnostics.Single().ToString());
    }

    [TestMethod]
    [DataRow("[]", "The root of a resource file must be an object.")]
    [DataRow("\"text\"", "The root of a resource file must be an object.")]
    public void Read_RootIsNoObject_ReportsInvalidJson(string json, string message)
    {
        var (resource, diagnostics) = Read(json);

        Assert.IsNull(resource);
        Assert.AreEqual(new Diagnostic(DiagnosticCodes.I18nInvalidJson, message, "texts/de.json"), diagnostics.Single());
    }

    [TestMethod]
    public void Read_SyntaxError_ReportsInvalidJson()
    {
        var (resource, diagnostics) = Read("{ \"a\": ");

        Assert.IsNull(resource);
        Assert.AreEqual(DiagnosticCodes.I18nInvalidJson, diagnostics.Single().Code);
    }

    [TestMethod]
    public void Read_NonStringValues_AreReportedAndSkipped()
    {
        var (resource, diagnostics) = Read("{ \"a\": { \"n\": 1, \"t\": true, \"s\": \"ok\" } }");

        CollectionAssert.AreEqual(
            new[]
            {
                "texts/de.json: error generator.i18n.invalidValue: Key \"a.n\" has a value of type number; only texts (strings) and nested objects are allowed.",
                "texts/de.json: error generator.i18n.invalidValue: Key \"a.t\" has a value of type boolean; only texts (strings) and nested objects are allowed.",
            },
            diagnostics.Select(d => d.ToString()).ToArray());
        Assert.AreEqual("a.s", resource?.Texts.Single().Key);
    }
}
