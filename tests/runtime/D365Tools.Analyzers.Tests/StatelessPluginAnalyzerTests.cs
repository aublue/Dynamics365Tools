// SPDX-License-Identifier: MIT

using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Analyzers.Tests;

[TestClass]
public sealed class StatelessPluginAnalyzerTests
{
    private static Task Run(string members, string declaration = "public class Sample : IPlugin") =>
        Harness.VerifyAsync<StatelessPluginAnalyzer>(
            $$"""
            using System;
            using System.Collections.Generic;
            using Microsoft.Xrm.Sdk;

            {{declaration}}
            {
                public void Execute(IServiceProvider serviceProvider) { }

                {{members}}
            }
            """);

    [TestMethod]
    public Task StaticField_Reported() => Run("private static int {|D365T005:counter|};");

    [TestMethod]
    public Task StaticFieldWithInitializer_Reported() =>
        Run("private static readonly int Fixed = 1; public static List<string> {|D365T005:Cache|} = new List<string>();");

    [TestMethod]
    public Task StaticAutoPropertyWithSetter_Reported() => Run("public static int {|D365T005:Counter|} { get; set; }");

    [TestMethod]
    public Task StaticFieldInBaseClassImplementingPlugin_Reported() =>
        Harness.VerifyAsync<StatelessPluginAnalyzer>(
            """
            using System;
            using Microsoft.Xrm.Sdk;

            public abstract class PluginBase : IPlugin
            {
                protected static string {|D365T005:last|} = "";
                public abstract void Execute(IServiceProvider serviceProvider);
            }

            public sealed class Derived : PluginBase
            {
                public override void Execute(IServiceProvider serviceProvider) { }
            }
            """);

    [TestMethod]
    public Task StaticReadonlyAndConst_Allowed() =>
        Run("""
            private static readonly string Name = "x";
            private const int Limit = 3;
            public static int Computed { get; } = 5;
            """);

    [TestMethod]
    public Task InstanceFields_Allowed() => Run("private int count; public string Name { get; set; } = \"\";");

    [TestMethod]
    public Task NonPluginClass_Allowed() =>
        Run("private static int counter;", "public class Helper");

    [TestMethod]
    public Task PluginStruct_NotAnalyzed() =>
        Run("private static int counter;", "public struct Sample : IPlugin");

    [TestMethod]
    public Task GeneratedFile_NotAnalyzed() =>
        Harness.VerifyFileAsync<StatelessPluginAnalyzer>(
            "Model.g.cs",
            """
            using System;
            using Microsoft.Xrm.Sdk;

            public class Generated : IPlugin
            {
                private static int counter;
                public void Execute(IServiceProvider serviceProvider) { }
            }
            """);

    [TestMethod]
    public Task WithoutSdk_NoDiagnostics() =>
        Harness.VerifyWithoutSdkAsync<StatelessPluginAnalyzer>("public class Plain { private static int counter; }");
}
