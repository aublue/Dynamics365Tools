// SPDX-License-Identifier: MIT

using System.Threading.Tasks;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Testing;

namespace D365Tools.Analyzers.Tests;

/// <summary>
/// Runs an analyzer over a source text that is compiled together with minimal Dataverse SDK stubs. Expected
/// diagnostics are marked in the source with <c>{|D365T001:code|}</c>.
/// </summary>
internal static class Harness
{
    /// <summary>The Dataverse SDK types the analyzers look at, reduced to the members the tests use.</summary>
    public const string Stubs = """
        using System;

        namespace Microsoft.Xrm.Sdk
        {
            public class DataCollection<TKey, TValue>
            {
                public TValue this[TKey key] { get => default!; set { } }
                public bool Contains(TKey key) => false;
            }

            public sealed class AttributeCollection : DataCollection<string, object> { }
            public sealed class ParameterCollection : DataCollection<string, object> { }
            public sealed class EntityImageCollection : DataCollection<string, Entity> { }

            public class Entity
            {
                public Entity() { }
                public Entity(string logicalName) { }
                public Entity(string logicalName, Guid id) { }
                public object this[string name] { get => null!; set { } }
                public AttributeCollection Attributes { get; } = new AttributeCollection();
                public T GetAttributeValue<T>(string name) => default!;
                public void SetAttributeValue(string name, object value) { }
                public bool Contains(string name) => false;
            }

            public interface IExecutionContext
            {
                ParameterCollection InputParameters { get; }
                ParameterCollection OutputParameters { get; }
                EntityImageCollection PreEntityImages { get; }
                EntityImageCollection PostEntityImages { get; }
            }

            public interface IPlugin { void Execute(IServiceProvider serviceProvider); }

            public class OrganizationRequest { }

            public interface IOrganizationService
            {
                Guid Create(Entity entity);
                void Update(Entity entity);
                void Delete(string entityName, Guid id);
                Entity Retrieve(string entityName, Guid id, Microsoft.Xrm.Sdk.Query.ColumnSet columns);
                object Execute(OrganizationRequest request);
                void Associate(string entityName, Guid id);
            }
        }

        namespace Microsoft.Xrm.Sdk.Query
        {
            public class ColumnSet
            {
                public ColumnSet() { }
                public ColumnSet(bool allColumns) { AllColumns = allColumns; }
                public ColumnSet(params string[] columns) { }
                public bool AllColumns { get; set; }
            }
        }

        namespace D365Tools.Runtime.Plugins
        {
            public enum PluginStage { PreValidation = 10, PreOperation = 20, MainOperation = 30, PostOperation = 40 }
            public enum PluginMode { Synchronous = 0, Asynchronous = 1 }
            public enum PluginImageType { Pre = 0, Post = 1, Both = 2 }
            public enum PluginRunAs { CallingUser = 0, System = 1, User = 2 }

            public static class PluginMessage
            {
                public const string Create = "Create";
                public const string Update = "Update";
                public const string Delete = "Delete";
                public const string Associate = "Associate";
                public const string SetState = "SetState";
            }

            [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
            public sealed class PluginStepAttribute : Attribute
            {
                public PluginStepAttribute(string message, string table, PluginStage stage, PluginMode mode = PluginMode.Synchronous) { }
                public PluginStepAttribute(string message, PluginStage stage, PluginMode mode = PluginMode.Synchronous) { }
                public int ExecutionOrder { get; set; }
                public string[] FilteringAttributes { get; set; }
                public string Name { get; set; }
                public bool AsyncAutoDelete { get; set; }
                public PluginRunAs RunAs { get; set; }
                public string RunAsUserKey { get; set; }
            }

            [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
            public sealed class PluginImageAttribute : Attribute
            {
                public PluginImageAttribute(string name, PluginImageType type, params string[] attributes) { }
                public string Step { get; set; }
            }

            public abstract class PluginBase : Microsoft.Xrm.Sdk.IPlugin
            {
                public void Execute(IServiceProvider serviceProvider) { }
            }

            [AttributeUsage(AttributeTargets.Class)]
            public sealed class CustomApiAttribute : Attribute
            {
                public CustomApiAttribute(string uniqueName) { }
            }
        }
        """;

    /// <summary>Verifies the marked diagnostics of <typeparamref name="TAnalyzer"/> in a file named Test0.cs.</summary>
    public static Task VerifyAsync<TAnalyzer>(string source)
        where TAnalyzer : DiagnosticAnalyzer, new() =>
        VerifyFileAsync<TAnalyzer>("Test0.cs", source);

    /// <summary>Verifies the marked diagnostics for a source that is added under the given file name.</summary>
    public static Task VerifyFileAsync<TAnalyzer>(string fileName, string source)
        where TAnalyzer : DiagnosticAnalyzer, new()
    {
        var test = new CSharpAnalyzerTest<TAnalyzer, DefaultVerifier>
        {
            ReferenceAssemblies = ReferenceAssemblies.NetStandard.NetStandard20,
        };
        test.TestState.Sources.Add(("Stubs.cs", Stubs));
        test.TestState.Sources.Add((fileName, source));
        return test.RunAsync();
    }

    /// <summary>Verifies explicit diagnostics (location markers <c>{|#0:code|}</c>), for example to check message arguments.</summary>
    public static Task VerifyExpectedAsync<TAnalyzer>(string source, params DiagnosticResult[] expected)
        where TAnalyzer : DiagnosticAnalyzer, new()
    {
        var test = new CSharpAnalyzerTest<TAnalyzer, DefaultVerifier>
        {
            ReferenceAssemblies = ReferenceAssemblies.NetStandard.NetStandard20,
        };
        test.TestState.Sources.Add(("Stubs.cs", Stubs));
        test.TestState.Sources.Add(("Test0.cs", source));
        test.ExpectedDiagnostics.AddRange(expected);
        return test.RunAsync();
    }

    /// <summary>Verifies a source without Dataverse SDK types, where the analyzer must stay silent.</summary>
    public static Task VerifyWithoutSdkAsync<TAnalyzer>(string source)
        where TAnalyzer : DiagnosticAnalyzer, new()
    {
        var test = new CSharpAnalyzerTest<TAnalyzer, DefaultVerifier>
        {
            ReferenceAssemblies = ReferenceAssemblies.NetStandard.NetStandard20,
            TestCode = source,
        };
        return test.RunAsync();
    }
}
