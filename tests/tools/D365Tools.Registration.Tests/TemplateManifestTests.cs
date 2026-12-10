// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Registration.Tests;

/// <summary>The reference plug-in assembly of the project template and its committed manifest.</summary>
[TestClass]
public sealed class TemplateManifestTests
{
    private static string Directory => Path.Combine(AppContext.BaseDirectory, "template-plugins");

    [TestMethod]
    public void Template_MatchesTheCommittedManifest()
    {
        var expected = File.ReadAllText(Path.Combine(Directory, "registration.json"));

        var actual = ManifestJson.Serialize(PluginManifestReader.Read(Path.Combine(Directory, "Acme.Plugins.dll")));

        Assert.IsTrue(
            ManifestJson.AreEqual(expected, actual),
            "Update templates/dataverse-project/backend/Plugins/registration.json with dvt plugin manifest if the change is intended.\n" + actual);
    }

    [TestMethod]
    public void Template_IsSignedAndDeclaresTheReferenceRegistrations()
    {
        var manifest = PluginManifestReader.Read(Path.Combine(Directory, "Acme.Plugins.dll"));

        Assert.IsNotNull(manifest.Assembly.PublicKeyToken);
        CollectionAssert.AreEqual(
            new[] { "Acme.Plugins.AccountNumberPlugin", "Acme.Plugins.CalculateScorePlugin" },
            manifest.PluginTypes.Select(type => type.TypeName).ToArray());
        CollectionAssert.AreEqual(
            new[] { "Account number: create", "Account number: update" },
            manifest.PluginTypes[0].Steps.Select(step => step.Name).ToArray());
        Assert.AreEqual("acme_CalculateScore", manifest.CustomApis.Single().UniqueName);
    }
}
