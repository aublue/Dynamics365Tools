// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Registration;

/// <summary>
/// Reads the registration manifest of a compiled plug-in assembly. The assembly is loaded into a
/// <see cref="MetadataLoadContext"/>: its metadata is read, its code never runs.
/// </summary>
public static class PluginManifestReader
{
    /// <summary>Reads the manifest of an assembly.</summary>
    /// <param name="assemblyPath">The path of the plug-in assembly.</param>
    /// <returns>The manifest.</returns>
    /// <exception cref="D365Exception">The file is missing, is not an assembly, or declares an invalid registration.</exception>
    public static PluginManifest Read(string assemblyPath)
    {
        var path = Path.GetFullPath(assemblyPath);
        if (!File.Exists(path))
        {
            throw new D365Exception(RegistrationErrorKeys.AssemblyNotFound, new TranslationArgument("path", assemblyPath));
        }

        using var context = new MetadataLoadContext(new PathAssemblyResolver(FrameworkPaths()), typeof(object).Assembly.GetName().Name);
        try
        {
            return ManifestBuilder.Build(context.LoadFromAssemblyPath(path));
        }
        catch (BadImageFormatException exception)
        {
            throw new D365Exception(
                new D365Error(RegistrationErrorKeys.AssemblyInvalid, new TranslationArgument("path", assemblyPath), new TranslationArgument("reason", exception.Message)),
                exception);
        }
    }

    /// <summary>
    /// The runtime's own assemblies, which forward the .NET Framework names. Other references (for example the SDK)
    /// are not needed: the registration attributes and their enums are compiled into the plug-in assembly, and
    /// attributes from unresolved assemblies are skipped.
    /// </summary>
    private static string[] FrameworkPaths() => Directory.GetFiles(RuntimeEnvironment.GetRuntimeDirectory(), "*.dll");
}
