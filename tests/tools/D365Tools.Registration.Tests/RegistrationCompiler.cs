// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace D365Tools.Registration.Tests;

/// <summary>
/// Compiles small plug-in-like assemblies with the real registration attribute sources into a temporary directory,
/// for registrations the sample plug-in cannot contain (invalid values, duplicates, missing references).
/// </summary>
internal sealed class RegistrationCompiler : IDisposable
{
    private static readonly string _runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;

    public RegistrationCompiler()
    {
        Directory = Path.Combine(Path.GetTempPath(), "dvt-registration-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(Directory);
    }

    public string Directory { get; }

    public static IEnumerable<SyntaxTree> AttributeSources() =>
        System.IO.Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "attribute-sources"), "*.cs")
            .Order(StringComparer.Ordinal)
            .Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), path: path));

    /// <summary>Compiles <paramref name="source"/> with the attribute sources into <c>name.dll</c>.</summary>
    public string Compile(string name, string source, string? subdirectory = null, params MetadataReference[] references) =>
        Emit(name, [.. AttributeSources(), CSharpSyntaxTree.ParseText(source)], subdirectory, null, references);

    /// <summary>Compiles a library without the attribute sources, for example a dependency.</summary>
    public string CompileLibrary(string name, string source, string subdirectory, byte[]? publicKey = null) =>
        Emit(name, [CSharpSyntaxTree.ParseText(source)], subdirectory, publicKey, []);

    public void Dispose() => System.IO.Directory.Delete(Directory, recursive: true);

    private string Emit(string name, SyntaxTree[] trees, string? subdirectory, byte[]? publicKey, MetadataReference[] references)
    {
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable);
        if (publicKey != null)
        {
            options = options.WithCryptoPublicKey([.. publicKey]).WithPublicSign(true);
        }

        var compilation = CSharpCompilation.Create(name, trees, [.. Framework(), .. references], options);
        var directory = Path.Combine(Directory, subdirectory ?? name);
        System.IO.Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, name + ".dll");
        var result = compilation.Emit(path);
        if (!result.Success)
        {
            throw new InvalidOperationException(string.Join(Environment.NewLine, result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        }

        return path;
    }

    private static IEnumerable<MetadataReference> Framework() =>
        new[] { "System.Private.CoreLib.dll", "System.Runtime.dll" }
            .Select(file => MetadataReference.CreateFromFile(Path.Combine(_runtimeDirectory, file)));
}
