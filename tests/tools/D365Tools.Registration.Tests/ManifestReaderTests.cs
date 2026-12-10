// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Linq;
using D365Tools.Runtime.Errors;
using Microsoft.CodeAnalysis;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Registration.Tests;

[TestClass]
public sealed class ManifestReaderTests : IDisposable
{
    private const string Usings = """
        using D365Tools.Runtime.Plugins;

        """;

    private readonly RegistrationCompiler _compiler = new();

    public void Dispose() => _compiler.Dispose();

    private PluginManifest Read(string source) =>
        PluginManifestReader.Read(_compiler.Compile("Sample", Usings + source));

    private D365Exception Fails(string source) =>
        Assert.ThrowsExactly<D365Exception>(() => Read(source));

    private static string Argument(D365Exception exception, string name) =>
        Convert.ToString(exception.Error.Arguments.Single(argument => argument.Name == name).Value, System.Globalization.CultureInfo.InvariantCulture)!;

    [TestMethod]
    public void MissingFile_FailsWithNotFound()
    {
        var exception = Assert.ThrowsExactly<D365Exception>(() => PluginManifestReader.Read(Path.Combine(_compiler.Directory, "missing.dll")));

        Assert.AreEqual("registration.assembly.notFound", exception.ErrorCode);
        Assert.AreEqual(Path.Combine(_compiler.Directory, "missing.dll"), Argument(exception, "path"));
    }

    [TestMethod]
    public void NotAnAssembly_FailsWithInvalid()
    {
        var path = Path.Combine(_compiler.Directory, "text.dll");
        File.WriteAllText(path, "not an assembly");

        var exception = Assert.ThrowsExactly<D365Exception>(() => PluginManifestReader.Read(path));

        Assert.AreEqual("registration.assembly.invalid", exception.ErrorCode);
        Assert.AreEqual(path, Argument(exception, "path"));
        Assert.AreNotEqual(string.Empty, Argument(exception, "reason"));
        Assert.IsInstanceOfType<BadImageFormatException>(exception.InnerException);
    }

    [TestMethod]
    public void NoRegistrations_GivesEmptyLists()
    {
        var manifest = Read("public sealed class Plain { } public enum Other { A }");

        Assert.AreEqual("Sample", manifest.Assembly.Name);
        Assert.AreEqual("0.0.0.0", manifest.Assembly.Version);
        Assert.AreEqual(0, manifest.PluginTypes.Count);
        Assert.AreEqual(0, manifest.CustomApis.Count);
    }

    [TestMethod]
    public void ImagesOnly_DoNotMakeAPluginType()
    {
        var manifest = Read("""[PluginImage("PreImage", PluginImageType.Pre, "name")] public sealed class ImageOnly { }""");

        Assert.AreEqual(0, manifest.PluginTypes.Count);
    }

    [TestMethod]
    public void SignedAssemblyWithCulture_ReportsTokenAndCulture()
    {
        var key = Convert.FromHexString(
            "0024000004800000940000000602000000240000525341310004000001000100" +
            "b5fc90e7027f67871e773a8fde8938c81dd402ba65b9201d60593e96c492651e" +
            "889cc13f1415ebb53fac1131ae0bd333c5ee6021672d9718ea31a8aebd0da007" +
            "2f25d87dba6fc90ffd598ed4da35e44c398c454307e8e33b8426143daec9f596" +
            "836f97c8f74750e5975c64e2189f45def46b2a2b1247adc3652bf5c308055da9");
        var path = _compiler.CompileLibrary("Signed", """[assembly: System.Reflection.AssemblyCulture("de")] [assembly: System.Reflection.AssemblyVersion("2.1.0.0")]""", "signed", key);

        var manifest = PluginManifestReader.Read(path);

        Assert.AreEqual("de", manifest.Assembly.Culture);
        Assert.AreEqual("2.1.0.0", manifest.Assembly.Version);
        // The token is the last eight bytes of the SHA-1 hash of the public key, in reverse order.
#pragma warning disable CA5350 // The strong-name token is defined with SHA-1.
        var hash = System.Security.Cryptography.SHA1.HashData(key);
#pragma warning restore CA5350
        Assert.AreEqual(Convert.ToHexStringLower(hash[^8..].Reverse().ToArray()), manifest.Assembly.PublicKeyToken);
    }

    [TestMethod]
    public void AttributesFromMissingReferences_AreSkipped()
    {
        var dependency = _compiler.CompileLibrary("Dependency", "public sealed class MarkerAttribute : System.Attribute { }", "dependency");

        var path = _compiler.Compile(
            "Sample",
            Usings + """[Marker] [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation)] public sealed class Marked { }""",
            "main",
            MetadataReference.CreateFromFile(dependency));
        var manifest = PluginManifestReader.Read(path);

        Assert.AreEqual("Marked", manifest.PluginTypes.Single().TypeName);
    }

    [TestMethod]
    public void UnnamedValues_FallBackToEmptyNames()
    {
        var manifest = Read("""
            [PluginStep(null!, PluginStage.PostOperation)]
            [PluginImage(null!, PluginImageType.Both, null!, "b", "a", "b")]
            [CustomApi(null!)]
            [CustomApiRequestParameter(null!, CustomApiParameterType.Guid)]
            [CustomApiResponseProperty(null!, CustomApiParameterType.StringArray)]
            public sealed class Unnamed { }
            """);

        var step = manifest.PluginTypes.Single().Steps.Single();
        Assert.AreEqual(string.Empty, step.Message);
        Assert.AreEqual("Unnamed: ", step.Name);
        Assert.AreEqual(string.Empty, step.Images.Single().Name);
        Assert.AreEqual("both", step.Images.Single().Type);
        CollectionAssert.AreEqual(new[] { "a", "b" }, step.Images.Single().Attributes.ToArray());
        var api = manifest.CustomApis.Single();
        Assert.AreEqual(string.Empty, api.UniqueName);
        Assert.AreEqual(string.Empty, api.RequestParameters.Single().UniqueName);
        Assert.AreEqual("guid", api.RequestParameters.Single().Type);
        Assert.AreEqual("stringArray", api.ResponseProperties.Single().Type);
    }

    [TestMethod]
    public void FilteringAttributes_AreDistinctAndSorted_EmptyMeansNone()
    {
        var manifest = Read("""
            [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation, FilteringAttributes = new[] { "name", "accountnumber", "name" })]
            [PluginStep(PluginMessage.Update, "contact", PluginStage.PostOperation, FilteringAttributes = new string[0])]
            [PluginStep(PluginMessage.Update, "lead", PluginStage.PostOperation, FilteringAttributes = null)]
            public sealed class Filtered { }
            """);

        var steps = manifest.PluginTypes.Single().Steps;
        CollectionAssert.AreEqual(new[] { "accountnumber", "name" }, steps[0].FilteringAttributes!.ToArray());
        Assert.IsNull(steps[1].FilteringAttributes);
        Assert.IsNull(steps[2].FilteringAttributes);
    }

    [TestMethod]
    public void StepsAndImages_AreSorted()
    {
        var manifest = Read("""
            [PluginStep(PluginMessage.Update, "contact", PluginStage.PostOperation)]
            [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation)]
            [PluginStep(PluginMessage.Update, "account", PluginStage.PreValidation)]
            [PluginStep(PluginMessage.Create, "account", PluginStage.PostOperation)]
            [PluginImage("b", PluginImageType.Post, "name")]
            [PluginImage("a", PluginImageType.Post, "name")]
            public sealed class Sorted { }
            [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation)]
            public sealed class Another { }
            """);

        Assert.AreEqual("Another", manifest.PluginTypes[0].TypeName);
        var steps = manifest.PluginTypes[1].Steps;
        CollectionAssert.AreEqual(
            new[] { "Create account postOperation", "Update account preValidation", "Update account postOperation", "Update contact postOperation" },
            steps.Select(step => step.Message + " " + step.Table + " " + step.Stage).ToArray());
        CollectionAssert.AreEqual(new[] { "a", "b" }, steps[0].Images.Select(image => image.Name).ToArray());
    }

    [TestMethod]
    [DataRow("SetState", "EntityMoniker")]
    [DataRow("SetStateDynamicEntity", "EntityMoniker")]
    [DataRow("Create", "Id")]
    [DataRow("Assign", "Target")]
    public void ImageMessageProperty_FollowsTheMessage(string message, string property)
    {
        var manifest = Read($$"""[PluginStep("{{message}}", "account", PluginStage.PostOperation)] [PluginImage("PostImage", PluginImageType.Post, "name")] public sealed class P { }""");

        Assert.AreEqual(property, manifest.PluginTypes.Single().Steps.Single().Images.Single().MessagePropertyName);
    }

    [TestMethod]
    public void CustomApiDefaultsAndFlags_AreRead()
    {
        var manifest = Read("""
            [CustomApi("acme_A", IsFunction = true, IsPrivate = true, ExecutePrivilegeName = "prvA", BindingType = CustomApiBindingType.EntityCollection, AllowedStepType = CustomApiStepType.SyncAndAsync)]
            public sealed class A { }
            [CustomApi("acme_B")]
            public sealed class B { }
            """);

        var first = manifest.CustomApis[0];
        Assert.IsTrue(first.IsFunction);
        Assert.IsTrue(first.IsPrivate);
        Assert.AreEqual("prvA", first.ExecutePrivilegeName);
        Assert.AreEqual("entityCollection", first.BindingType);
        Assert.AreEqual("syncAndAsync", first.AllowedStepType);
        var second = manifest.CustomApis[1];
        Assert.AreEqual("acme_B", second.UniqueName);
        Assert.AreEqual("global", second.BindingType);
        Assert.AreEqual("none", second.AllowedStepType);
        Assert.IsNull(second.DisplayName);
        Assert.IsNull(second.Description);
        Assert.IsNull(second.BoundTable);
        Assert.AreEqual(0, second.RequestParameters.Count);
    }

    [TestMethod]
    public void DuplicateStep_Fails()
    {
        var exception = Fails("""
            [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation, Name = "first")]
            [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation, PluginMode.Asynchronous, Name = "second")]
            public sealed class Twice { }
            """);

        Assert.AreEqual("registration.step.duplicate", exception.ErrorCode);
        Assert.AreEqual("Twice", Argument(exception, "type"));
        StringAssert.StartsWith(Argument(exception, "step"), "first", StringComparison.Ordinal);
    }

    [TestMethod]
    public void ImageForUnknownStep_Fails()
    {
        var exception = Fails("""
            [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation, Name = "update")]
            [PluginImage("PreImage", PluginImageType.Pre, "name", Step = "other")]
            public sealed class Unknown { }
            """);

        Assert.AreEqual("registration.image.stepUnknown", exception.ErrorCode);
        Assert.AreEqual("Unknown", Argument(exception, "type"));
        Assert.AreEqual("PreImage", Argument(exception, "image"));
        Assert.AreEqual("other", Argument(exception, "step"));
    }

    [TestMethod]
    [DataRow("(PluginStage)15", "PluginMode.Synchronous", "", "Stage", "15")]
    [DataRow("PluginStage.PostOperation", "(PluginMode)7", "", "Mode", "7")]
    [DataRow("PluginStage.PostOperation", "PluginMode.Synchronous", ", RunAs = (PluginRunAs)9", "RunAs", "9")]
    public void UnknownStepValue_Fails(string stage, string mode, string named, string property, string value)
    {
        var exception = Fails($$"""[PluginStep(PluginMessage.Update, "account", {{stage}}, {{mode}}{{named}})] public sealed class Odd { }""");

        Assert.AreEqual("registration.attribute.valueUnknown", exception.ErrorCode);
        Assert.AreEqual("Odd", Argument(exception, "type"));
        Assert.AreEqual(property, Argument(exception, "name"));
        Assert.AreEqual(value, Argument(exception, "value"));
    }

    [TestMethod]
    [DataRow("""[PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation)] [PluginImage("I", (PluginImageType)5, "name")]""", "Type")]
    [DataRow("""[CustomApi("acme_X", BindingType = (CustomApiBindingType)5)]""", "BindingType")]
    [DataRow("""[CustomApi("acme_X", AllowedStepType = (CustomApiStepType)5)]""", "AllowedStepType")]
    [DataRow("""[CustomApi("acme_X")] [CustomApiRequestParameter("P", (CustomApiParameterType)99)]""", "Type")]
    [DataRow("""[CustomApi("acme_X")] [CustomApiResponseProperty("P", (CustomApiParameterType)99)]""", "Type")]
    public void UnknownOtherValue_Fails(string attributes, string property)
    {
        var exception = Fails(attributes + " public sealed class Odd { }");

        Assert.AreEqual("registration.attribute.valueUnknown", exception.ErrorCode);
        Assert.AreEqual(property, Argument(exception, "name"));
    }
}
