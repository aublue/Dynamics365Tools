// SPDX-License-Identifier: MIT

using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Analyzers.Tests;

[TestClass]
public sealed class ServiceCallInLoopAnalyzerTests
{
    private static Task Run(string body) =>
        Harness.VerifyAsync<ServiceCallInLoopAnalyzer>(
            $$"""
            using System;
            using System.Collections.Generic;
            using Microsoft.Xrm.Sdk;
            using Microsoft.Xrm.Sdk.Query;

            public class Plain { public void Create(Entity entity) { } }

            public class Sample
            {
                public void Run(IOrganizationService service, List<Entity> items, Plain plain, ColumnSet columns)
                {
                    {{body}}
                }
            }
            """);

    [TestMethod]
    public Task CreateInForeach_Reported() =>
        Run("foreach (var item in items) { {|D365T004:service.Create(item)|}; }");

    [TestMethod]
    public Task UpdateInFor_Reported() =>
        Run("for (var i = 0; i < items.Count; i++) { {|D365T004:service.Update(items[i])|}; }");

    [TestMethod]
    public Task DeleteInWhile_Reported() =>
        Run("while (items.Count > 0) { {|D365T004:service.Delete(\"a\", Guid.Empty)|}; items.RemoveAt(0); }");

    [TestMethod]
    public Task RetrieveInDo_Reported() =>
        Run("do { {|D365T004:service.Retrieve(\"a\", Guid.Empty, columns)|}; } while (items.Count > 0);");

    [TestMethod]
    public Task ExecuteInNestedLoop_Reported() =>
        Run("foreach (var a in items) { if (a != null) { foreach (var b in items) { {|D365T004:service.Execute(new OrganizationRequest())|}; } } }");

    [TestMethod]
    public Task CallInForCondition_Reported() =>
        Run("for (var i = 0; {|D365T004:service.Retrieve(\"a\", Guid.Empty, columns)|} == null; i++) { }");

    [TestMethod]
    public Task CallInForeachCollection_Allowed() =>
        Run("""
            foreach (var item in new[] { service.Retrieve("a", Guid.Empty, columns) }) { }
            """);

    [TestMethod]
    public Task CallInForInitializer_Allowed() =>
        Run("""for (var first = service.Retrieve("a", Guid.Empty, columns); first == null; first = null) { }""");

    [TestMethod]
    public Task CallOutsideLoop_Allowed() => Run("service.Create(items[0]);");

    [TestMethod]
    public Task CallInLambdaDefinedInLoop_Allowed() =>
        Run("foreach (var item in items) { Action run = () => service.Create(item); }");

    [TestMethod]
    public Task CallInLocalFunctionInLoop_Allowed() =>
        Run("foreach (var item in items) { void Local() => service.Create(item); }");

    [TestMethod]
    public Task OtherServiceMethodInLoop_Allowed() =>
        Run("foreach (var item in items) { service.Associate(\"a\", Guid.Empty); }");

    [TestMethod]
    public Task OtherTypeInLoop_Allowed() =>
        Run("foreach (var item in items) { plain.Create(item); }");

    [TestMethod]
    public Task ImplementationOfService_Reported() =>
        Harness.VerifyAsync<ServiceCallInLoopAnalyzer>(
            """
            using System;
            using System.Collections.Generic;
            using Microsoft.Xrm.Sdk;
            using Microsoft.Xrm.Sdk.Query;

            public sealed class Client : IOrganizationService
            {
                public Guid Create(Entity entity) => Guid.Empty;
                public void Update(Entity entity) { }
                public void Delete(string entityName, Guid id) { }
                public Entity Retrieve(string entityName, Guid id, ColumnSet columns) => new Entity();
                public object Execute(OrganizationRequest request) => request;
                public void Associate(string entityName, Guid id) { }
            }

            public class Sample
            {
                public void Run(Client client, List<Entity> items)
                {
                    foreach (var item in items) { {|D365T004:client.Create(item)|}; }
                }
            }
            """);

    [TestMethod]
    public Task GeneratedFile_NotAnalyzed() =>
        Harness.VerifyFileAsync<ServiceCallInLoopAnalyzer>(
            "Model.g.cs",
            """
            using Microsoft.Xrm.Sdk;

            public class Generated
            {
                public void Run(IOrganizationService service, Entity[] items)
                {
                    foreach (var item in items) { service.Create(item); }
                }
            }
            """);

    [TestMethod]
    public Task WithoutSdk_NoDiagnostics() =>
        Harness.VerifyWithoutSdkAsync<ServiceCallInLoopAnalyzer>("public class Plain { }");
}
