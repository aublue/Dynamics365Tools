// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Registration.Tests;

/// <summary>The manifest of the sample plug-in project (net462, runtime shared items, registration attributes).</summary>
[TestClass]
public sealed class SampleManifestTests
{
    public static string SampleDirectory => Path.Combine(AppContext.BaseDirectory, "sample-plugins");

    public static string SampleAssembly => Path.Combine(SampleDirectory, "D365Tools.Samples.Plugins.dll");

    [TestMethod]
    public void Sample_MatchesTheGoldenManifest()
    {
        var expected = File.ReadAllText(Path.Combine(SampleDirectory, "registration.json"));

        var actual = ManifestJson.Serialize(PluginManifestReader.Read(SampleAssembly));

        Assert.IsTrue(
            ManifestJson.AreEqual(expected, actual),
            "Update tests/fixtures/plugins/D365Tools.Samples.Plugins/registration.json with dvt plugin manifest if the change is intended.\n" + actual);
    }

    [TestMethod]
    public void Sample_ReadsAssemblyTypesStepsAndImages()
    {
        var manifest = PluginManifestReader.Read(SampleAssembly);

        Assert.AreEqual(1, manifest.FormatVersion);
        Assert.AreEqual("D365Tools.Samples.Plugins", manifest.Assembly.Name);
        Assert.AreEqual("1.0.0.0", manifest.Assembly.Version);
        Assert.AreEqual("neutral", manifest.Assembly.Culture);
        Assert.IsNull(manifest.Assembly.PublicKeyToken);
        CollectionAssert.AreEqual(
            new[]
            {
                "D365Tools.Samples.Plugins.AccountFollowUpPlugin",
                "D365Tools.Samples.Plugins.AccountNumberPlugin",
                "D365Tools.Samples.Plugins.AssociationPlugin",
                "D365Tools.Samples.Plugins.CalculateScorePlugin",
            },
            manifest.PluginTypes.Select(type => type.TypeName).ToArray());

        var followUp = manifest.PluginTypes[0].Steps;
        Assert.AreEqual("Create", followUp[0].Message);
        Assert.AreEqual("Delete", followUp[1].Message);
        Assert.AreEqual("postOperation", followUp[0].Stage);
        Assert.AreEqual("asynchronous", followUp[0].Mode);
        Assert.AreEqual(10, followUp[0].ExecutionOrder);
        Assert.IsTrue(followUp[0].AsyncAutoDelete);
        Assert.AreEqual("user", followUp[0].RunAs);
        Assert.AreEqual("integration", followUp[0].RunAsUserKey);
        Assert.AreEqual("account-follow-up", followUp[0].ConfigurationKey);
        Assert.AreEqual("system", followUp[1].RunAs);
        Assert.AreEqual("PostImage", followUp[0].Images.Single().Name);
        Assert.AreEqual("Id", followUp[0].Images.Single().MessagePropertyName);
        Assert.AreEqual("post", followUp[0].Images.Single().Type);
        Assert.AreEqual("PreImage", followUp[1].Images.Single().Name);
        Assert.AreEqual("Target", followUp[1].Images.Single().MessagePropertyName);
        CollectionAssert.AreEqual(new[] { "name", "ownerid" }, followUp[1].Images.Single().Attributes.ToArray());

        var number = manifest.PluginTypes[1].Steps.Single();
        Assert.AreEqual("D365Tools.Samples.Plugins.AccountNumberPlugin: Update of account", number.Name);
        Assert.AreEqual("Checks the account number when the name changes.", number.Description);
        Assert.AreEqual("synchronous", number.Mode);
        Assert.AreEqual(1, number.ExecutionOrder);
        Assert.AreEqual("callingUser", number.RunAs);
        CollectionAssert.AreEqual(new[] { "accountnumber", "name" }, number.FilteringAttributes!.ToArray());

        var association = manifest.PluginTypes[2].Steps.Single();
        Assert.IsNull(association.Table);
        Assert.IsNull(association.FilteringAttributes);
        Assert.AreEqual("D365Tools.Samples.Plugins.AssociationPlugin: Associate", association.Name);
        Assert.AreEqual(0, manifest.PluginTypes[3].Steps.Count);
    }

    [TestMethod]
    public void Sample_ReadsTheCustomApi()
    {
        var manifest = PluginManifestReader.Read(SampleAssembly);

        var api = manifest.CustomApis.Single();
        Assert.AreEqual("acme_CalculateScore", api.UniqueName);
        Assert.AreEqual(manifest.PluginTypes[3].Id, api.PluginTypeId);
        Assert.AreEqual("Calculate score", api.DisplayName);
        Assert.AreEqual("entity", api.BindingType);
        Assert.AreEqual("acme_project", api.BoundTable);
        Assert.AreEqual("asyncOnly", api.AllowedStepType);
        Assert.IsFalse(api.IsFunction);
        Assert.IsFalse(api.IsPrivate);
        Assert.IsNull(api.ExecutePrivilegeName);
        CollectionAssert.AreEqual(new[] { "Account", "AsOf", "IncludeBudget", "Target", "Weight" }, api.RequestParameters.Select(p => p.UniqueName).ToArray());
        CollectionAssert.AreEqual(new bool?[] { true, true, true, false, false }, api.RequestParameters.Select(p => p.IsOptional).ToArray());
        Assert.AreEqual("entityReference", api.RequestParameters[0].Type);
        Assert.AreEqual("account", api.RequestParameters[0].Table);
        Assert.AreEqual("Weight of the budget.", api.RequestParameters[4].Description);
        CollectionAssert.AreEqual(new[] { "picklist", "decimal", "string" }, api.ResponseProperties.Select(p => p.Type).ToArray());
        Assert.IsTrue(api.ResponseProperties.All(p => p.IsOptional == null));
        Assert.AreEqual("Score", api.ResponseProperties[1].DisplayName);
    }

    [TestMethod]
    public void Sample_IdsAreDerivedFromTheNames()
    {
        var manifest = PluginManifestReader.Read(SampleAssembly);
        var type = manifest.PluginTypes[1];
        var step = type.Steps.Single();

        Assert.AreEqual(DeterministicId.Create("assembly:D365Tools.Samples.Plugins"), manifest.Assembly.Id);
        Assert.AreEqual(DeterministicId.Create("type:D365Tools.Samples.Plugins/" + type.TypeName), type.Id);
        Assert.AreEqual(DeterministicId.Create("step:D365Tools.Samples.Plugins/" + type.TypeName + "/Update/account/20"), step.Id);
        Assert.AreEqual(DeterministicId.Create("image:" + step.Id.ToString("D") + "/PreImage"), step.Images.Single().Id);
        var api = manifest.CustomApis.Single();
        Assert.AreEqual(DeterministicId.Create("customapi:acme_CalculateScore"), api.Id);
        Assert.AreEqual(DeterministicId.Create("customapi-request:acme_CalculateScore/Account"), api.RequestParameters[0].Id);
        Assert.AreEqual(DeterministicId.Create("customapi-response:acme_CalculateScore/Rating"), api.ResponseProperties[0].Id);
        Assert.AreEqual(
            DeterministicId.Create("step:D365Tools.Samples.Plugins/D365Tools.Samples.Plugins.AssociationPlugin/Associate//40"),
            manifest.PluginTypes[2].Steps.Single().Id);
    }

    [TestMethod]
    public void Sample_ReadTwice_GivesTheSameFile()
    {
        Assert.AreEqual(
            ManifestJson.Serialize(PluginManifestReader.Read(SampleAssembly)),
            ManifestJson.Serialize(PluginManifestReader.Read(SampleAssembly)));
    }
}
