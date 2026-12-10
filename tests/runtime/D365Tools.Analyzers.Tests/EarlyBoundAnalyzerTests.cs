// SPDX-License-Identifier: MIT

using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Analyzers.Tests;

[TestClass]
public sealed class EarlyBoundAnalyzerTests
{
    private static Task Run(string body) =>
        Harness.VerifyAsync<EarlyBoundAnalyzer>(
            $$"""
            using System;
            using System.Collections.Generic;
            using Microsoft.Xrm.Sdk;

            public class Account : Entity { }

            public static class Fields { public const string Name = "name"; }

            public class Sample
            {
                public void Run(Entity entity, Account account, Dictionary<string, object> map, List<string> list)
                {
                    {{body}}
                }
            }
            """);

    [TestMethod]
    public Task IndexerRead_Literal_Reported() => Run("""var value = {|D365T001:entity["name"]|};""");

    [TestMethod]
    public Task IndexerWrite_Literal_Reported() => Run("""{|D365T001:entity["name"]|} = 1;""");

    [TestMethod]
    public Task IndexerOnEarlyBoundType_Literal_Reported() => Run("""var value = {|D365T001:account["name"]|};""");

    [TestMethod]
    public Task GetAttributeValue_Literal_Reported() =>
        Run("""var value = {|D365T001:entity.GetAttributeValue<string>("name")|};""");

    [TestMethod]
    public Task SetAttributeValue_Literal_Reported() =>
        Run("""{|D365T001:entity.SetAttributeValue("name", 1)|};""");

    [TestMethod]
    public Task Contains_Literal_Reported() => Run("""var has = {|D365T001:entity.Contains("name")|};""");

    [TestMethod]
    public Task AttributesIndexer_Literal_Reported() => Run("""var value = {|D365T001:entity.Attributes["name"]|};""");

    [TestMethod]
    public Task AttributesContains_Literal_Reported() => Run("""var has = {|D365T001:entity.Attributes.Contains("name")|};""");

    [TestMethod]
    public Task NewEntity_Literal_Reported() => Run("""var created = {|D365T001:new Entity("account")|};""");

    [TestMethod]
    public Task NewEntityWithId_Literal_Reported() =>
        Run("""var created = {|D365T001:new Entity("account", Guid.Empty)|};""");

    [TestMethod]
    public Task Constant_Allowed() =>
        Run("""
            var value = entity[Fields.Name];
            var other = entity.GetAttributeValue<string>(Fields.Name);
            entity.SetAttributeValue(Fields.Name, 1);
            var has = entity.Attributes.Contains(Fields.Name);
            """);

    [TestMethod]
    public Task Variable_Allowed() =>
        Run("""
            var name = "name";
            var value = entity[name];
            var created = new Entity(name);
            """);

    [TestMethod]
    public Task NewEntityWithoutArguments_Allowed() => Run("var created = new Entity();");

    [TestMethod]
    public Task OtherMethodsWithLiteral_Allowed() => Run("""var same = entity.Equals("name");""");

    [TestMethod]
    public Task OtherTypesWithLiteral_Allowed() =>
        Run("""
            var value = map["name"];
            var has = list.Contains("name");
            var builder = new System.Text.StringBuilder("name");
            """);

    [TestMethod]
    public Task GeneratedFile_NotAnalyzed() =>
        Harness.VerifyFileAsync<EarlyBoundAnalyzer>(
            "Model.g.cs",
            """
            using Microsoft.Xrm.Sdk;

            public class Generated
            {
                public object Run(Entity entity) => entity["name"];
            }
            """);

    [TestMethod]
    public Task WithoutSdk_NoDiagnostics() =>
        Harness.VerifyWithoutSdkAsync<EarlyBoundAnalyzer>("public class Plain { public string Run(string[] a) => a[0] + \"x\"; }");
}
