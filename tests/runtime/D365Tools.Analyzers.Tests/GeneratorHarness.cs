// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using D365Tools.Analyzers.Registration;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using D365Tools.Runtime.Plugins;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Analyzers.Tests;

/// <summary>
/// Runs the registration check generator over a C# 7.3 source that is compiled against the real plug-in runtime, so
/// the generated code must compile with the oldest language version plug-ins may use.
/// </summary>
internal static class GeneratorHarness
{
    private static readonly CSharpParseOptions ParseOptions = new CSharpParseOptions(LanguageVersion.CSharp7_3);

    private static readonly MetadataReference[] References =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Concat(new[] { typeof(PluginBase), typeof(IPlugin), typeof(D365Exception), typeof(TranslationKey) }.Select(type => type.Assembly.Location))
            .Distinct(StringComparer.Ordinal)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToArray();

    /// <summary>Generates for the source and asserts that generator and compilation report nothing.</summary>
    public static (GeneratorRunResult Run, Compilation Output) Generate(string source)
    {
        var compilation = CSharpCompilation.Create(
            "Plugins" + Guid.NewGuid().ToString("N"),
            new[] { CSharpSyntaxTree.ParseText(source, ParseOptions) },
            References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
                // Like the .NET SDK: unify the framework versions the Xrm SDK was built against without a warning.
                .WithSpecificDiagnosticOptions(new Dictionary<string, ReportDiagnostic> { ["CS1701"] = ReportDiagnostic.Suppress, ["CS1702"] = ReportDiagnostic.Suppress }));
        var driver = CSharpGeneratorDriver.Create(new[] { new RegistrationCheckGenerator().AsSourceGenerator() }, parseOptions: ParseOptions)
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
        var problems = diagnostics.Concat(output.GetDiagnostics()).Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning).Select(diagnostic => diagnostic.ToString());
        Assert.AreEqual(string.Empty, string.Join("\n", problems));
        return (driver.GetRunResult().Results.Single(), output);
    }

    /// <summary>The generated files by hint name.</summary>
    public static IReadOnlyDictionary<string, string> Files(string source) =>
        Generate(source).Run.GeneratedSources.ToDictionary(file => file.HintName, file => file.SourceText.ToString(), StringComparer.Ordinal);

    /// <summary>The text of the only generated file.</summary>
    public static string Single(string source) => Files(source).Values.Single();

    /// <summary>Compiles source and generated code into an assembly and loads it.</summary>
    public static Assembly Load(string source)
    {
        using var stream = new MemoryStream();
        var result = Generate(source).Output.Emit(stream);
        Assert.IsTrue(result.Success);
        return Assembly.Load(stream.ToArray());
    }
}
