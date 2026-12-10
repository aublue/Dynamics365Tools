// SPDX-License-Identifier: MIT

using System.Threading.Tasks;
using Microsoft.CodeAnalysis.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Analyzers.Tests;

[TestClass]
public sealed class PluginForbiddenApiAnalyzerTests
{
    private static Task Run(string members, string declaration = "public class Sample : IPlugin") =>
        Harness.VerifyAsync<PluginForbiddenApiAnalyzer>(
            $$"""
            using System;
            using System.Net.Http;
            using System.Threading;
            using System.Threading.Tasks;
            using Microsoft.Xrm.Sdk;

            {{declaration}}
            {
                public void Execute(IServiceProvider serviceProvider) { }

                {{members}}
            }
            """);

    [TestMethod]
    public Task ThreadSleep_Reported() => Run("public void Wait() { {|D365T006:Thread.Sleep(10)|}; }");

    [TestMethod]
    public Task TaskRun_Reported() => Run("public void Start() { {|D365T006:Task.Run(() => { })|}; }");

    [TestMethod]
    public Task TaskRunGeneric_Reported() => Run("public void Start() { var t = {|D365T006:Task.Run(() => 1)|}; }");

    [TestMethod]
    public Task TaskRunInLambda_Reported() =>
        Run("public void Start() { Action a = () => { {|D365T006:Thread.Sleep(1)|}; }; }");

    [TestMethod]
    public Task AsyncVoid_Reported() => Run("public async void {|D365T006:Later|}() { await Task.Delay(1); }");

    [TestMethod]
    public Task NewHttpClient_Reported() => Run("public void Call() { var client = {|D365T006:new HttpClient()|}; }");

    [TestMethod]
    [DataRow("public void Wait() { {|#0:Thread.Sleep(10)|}; }", "Thread.Sleep")]
    [DataRow("public void Start() { {|#0:Task.Run(() => { })|}; }", "Task.Run")]
    [DataRow("public void Call() { var c = {|#0:new HttpClient()|}; }", "new HttpClient()")]
    [DataRow("public async void {|#0:Later|}() { await Task.Delay(1); }", "async void")]
    public Task Message_NamesTheApi(string members, string api) =>
        Harness.VerifyExpectedAsync<PluginForbiddenApiAnalyzer>(
            $$"""
            using System;
            using System.Net.Http;
            using System.Threading;
            using System.Threading.Tasks;
            using Microsoft.Xrm.Sdk;

            public class Sample : IPlugin
            {
                public void Execute(IServiceProvider serviceProvider) { }

                {{members}}
            }
            """,
            new DiagnosticResult(Descriptors.ForbiddenPluginApi).WithLocation(0).WithArguments(api));

    [TestMethod]
    public Task AsyncTask_Allowed() => Run("public async Task Later() { await Task.Delay(1); }");

    [TestMethod]
    public Task SyncVoid_Allowed() => Run("public void Plain() { }");

    [TestMethod]
    public Task OtherThreadAndTaskMembers_Allowed() =>
        Run("public void Other() { var t = Task.CompletedTask; Thread.Yield(); var id = Thread.CurrentThread; }");

    [TestMethod]
    public Task OtherNewObjects_Allowed() => Run("public void Other() { var handler = new HttpClientHandler(); var o = new object(); }");

    [TestMethod]
    public Task NonPluginClass_Allowed() =>
        Run(
            "public async void Later() { Thread.Sleep(1); Task.Run(() => { }); var c = new HttpClient(); await Task.Delay(1); }",
            "public class Helper");

    [TestMethod]
    public Task GeneratedFile_NotAnalyzed() =>
        Harness.VerifyFileAsync<PluginForbiddenApiAnalyzer>(
            "Model.g.cs",
            """
            using System;
            using System.Threading;
            using Microsoft.Xrm.Sdk;

            public class Generated : IPlugin
            {
                public void Execute(IServiceProvider serviceProvider) { Thread.Sleep(1); }
            }
            """);

    [TestMethod]
    public Task WithoutSdk_NoDiagnostics() =>
        Harness.VerifyWithoutSdkAsync<PluginForbiddenApiAnalyzer>("public class Plain { }");

    [TestMethod]
    public Task WithoutHttpAndThreadTypes_NoCrash() =>
        Harness.VerifyAsync<PluginForbiddenApiAnalyzer>(
            """
            using System;
            using Microsoft.Xrm.Sdk;

            public class Sample : IPlugin
            {
                public void Execute(IServiceProvider serviceProvider) { }
            }
            """);
}
