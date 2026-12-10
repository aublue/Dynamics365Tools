// SPDX-License-Identifier: MIT

using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Analyzers.Tests;

[TestClass]
public sealed class PluginContextAnalyzerTests
{
    private static Task Run(string body) =>
        Harness.VerifyAsync<PluginContextAnalyzer>(
            $$"""
            using System.Collections.Generic;
            using Microsoft.Xrm.Sdk;

            public class Sample
            {
                private const string Key = "Target";

                public void Run(IExecutionContext context, Dictionary<string, object> map)
                {
                    {{body}}
                }
            }
            """);

    [TestMethod]
    public Task InputParametersTarget_Literal_Reported() =>
        Run("""var target = {|D365T002:context.InputParameters["Target"]|};""");

    [TestMethod]
    public Task PreEntityImages_Literal_Reported() =>
        Run("""var image = {|D365T002:context.PreEntityImages["PreImage"]|};""");

    [TestMethod]
    public Task PostEntityImages_Literal_Reported() =>
        Run("""var image = {|D365T002:context.PostEntityImages["PostImage"]|};""");

    [TestMethod]
    public Task NonLiteralKey_Allowed() =>
        Run("""
            var name = "Target";
            var a = context.InputParameters[name];
            var b = context.InputParameters[Key];
            var c = context.PreEntityImages[Key];
            """);

    [TestMethod]
    public Task OutputParameters_Allowed() => Run("""var value = context.OutputParameters["Result"];""");

    [TestMethod]
    public Task ParameterCollectionOutsideContext_Allowed() =>
        Run("""
            ParameterCollection local = context.InputParameters;
            var value = local["Target"];
            """);

    [TestMethod]
    public Task InputParametersNamedPropertyOfOtherType_Allowed() =>
        Harness.VerifyAsync<PluginContextAnalyzer>(
            """
            using System.Collections.Generic;

            public class Holder { public Dictionary<string, object> InputParameters { get; } = new Dictionary<string, object>(); }

            public class Sample { public object Run(Holder holder) => holder.InputParameters["Target"]; }
            """);

    [TestMethod]
    public Task OtherCollections_Allowed() => Run("""var value = map["Target"];""");

    [TestMethod]
    public Task GeneratedFile_NotAnalyzed() =>
        Harness.VerifyFileAsync<PluginContextAnalyzer>(
            "Model.generated.cs",
            """
            using Microsoft.Xrm.Sdk;

            public class Generated
            {
                public object Run(IExecutionContext context) => context.InputParameters["Target"];
            }
            """);

    [TestMethod]
    public Task WithoutSdk_NoDiagnostics() =>
        Harness.VerifyWithoutSdkAsync<PluginContextAnalyzer>("public class Plain { }");
}
