// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Solutions;

/// <summary>The version of a solution before and after a change.</summary>
/// <param name="Previous">The version found in the manifest.</param>
/// <param name="Current">The version written to the manifest.</param>
public sealed record VersionChange(SolutionVersion Previous, SolutionVersion Current);

/// <summary>Reads and edits the version in <c>Other/Solution.xml</c> of an unpacked solution (replaces the crashing <c>pac solution version</c>).</summary>
public static class SolutionManifest
{
    private static readonly string[] _versionPath = ["ImportExportXml", "SolutionManifest"];

    /// <summary>Sets the version.</summary>
    /// <param name="folder">The unpacked solution folder.</param>
    /// <param name="version">The new version.</param>
    /// <returns>The change.</returns>
    public static VersionChange SetVersion(string folder, SolutionVersion version) => Edit(folder, _ => version);

    /// <summary>Increases one part of the version.</summary>
    /// <param name="folder">The unpacked solution folder.</param>
    /// <param name="part">The part to increase.</param>
    /// <returns>The change.</returns>
    public static VersionChange BumpVersion(string folder, VersionPart part) => Edit(folder, current => current.Bump(part));

    private static VersionChange Edit(string folder, Func<SolutionVersion, SolutionVersion> change)
    {
        var path = Path.Combine(folder, "Other", "Solution.xml");
        if (!File.Exists(path))
        {
            throw new D365Exception(SolutionErrorKeys.ManifestNotFound, new TranslationArgument("path", path));
        }

        var document = XmlText.Read(File.ReadAllBytes(path), path);
        var tokens = XmlScanner.Scan(document.Text);
        var index = FindVersionText(tokens);
        if (index < 0)
        {
            throw new D365Exception(SolutionErrorKeys.ManifestVersionMissing, new TranslationArgument("path", path));
        }

        var previous = SolutionVersion.Parse(tokens[index].Text.Trim());
        var current = change(previous);
        tokens[index] = tokens[index] with { Text = current.ToString() };
        File.WriteAllBytes(path, XmlText.Write(string.Concat(tokens.Select(token => token.Text)), document.HasBom));
        return new VersionChange(previous, current);
    }

    private static int FindVersionText(List<XmlToken> tokens)
    {
        var stack = new List<string>();
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (token.Kind == XmlTokenKind.EndTag)
            {
                stack.RemoveAt(stack.Count - 1);
            }
            else if (token.Kind == XmlTokenKind.StartTag)
            {
                var name = TagParts.Parse(token.Text).Name;
                if (name == "Version" && stack.SequenceEqual(_versionPath))
                {
                    return tokens[i + 1].Kind == XmlTokenKind.Text ? i + 1 : -1;
                }

                stack.Add(name);
            }
        }

        return -1;
    }
}
