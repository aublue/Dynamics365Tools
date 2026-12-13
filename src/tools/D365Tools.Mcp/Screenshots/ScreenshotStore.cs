// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.Encodings.Web;
using System.Text.Json;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Mcp.Screenshots;

/// <summary>
/// Writes screenshots to <c>docs/screenshots</c> of the project root: the image and a metadata file with the same name.
/// Names are checked before (letters, digits, <c>-</c>, <c>_</c>), so no path can leave the folder; the folders and the
/// files must not be links, so nothing is written outside the project through one.
/// </summary>
internal sealed class ScreenshotStore
{
    /// <summary>The folder below the project root, with forward slashes.</summary>
    public const string Folder = "docs/screenshots";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly string _root;

    public ScreenshotStore(string root)
    {
        _root = Path.GetFullPath(root);
    }

    /// <summary>Writes the image and its metadata.</summary>
    /// <param name="name">The checked name without extension.</param>
    /// <param name="png">The image.</param>
    /// <param name="metadata">The metadata.</param>
    /// <returns>The paths of both files relative to the project root, with forward slashes.</returns>
    /// <exception cref="D365Exception"><see cref="McpErrorKeys.ScreenshotPathInvalid"/>.</exception>
    public (string Image, string Metadata) Save(string name, byte[] png, JsonObject metadata)
    {
        var folder = Prepare();
        var image = Target(folder, name + ".png");
        var text = Target(folder, name + ".json");
        File.WriteAllBytes(image, png);
        File.WriteAllText(text, metadata.ToJsonString(Indented) + "\n");
        return (Folder + "/" + name + ".png", Folder + "/" + name + ".json");
    }

    /// <summary>Reads the commit the working tree is on, from the git metadata files (no git process).</summary>
    /// <returns>The commit id, or null when the root is not a git working tree or the reference cannot be found.</returns>
    public string? Commit() => GitHead.Read(_root);

    private string Prepare()
    {
        var current = _root;
        foreach (var part in Folder.Split('/'))
        {
            current = Path.Combine(current, part);
            if (new DirectoryInfo(current) is { Exists: true, LinkTarget: not null } || File.Exists(current))
            {
                throw Invalid(current);
            }

            Directory.CreateDirectory(current);
        }

        return current;
    }

    private static string Target(string folder, string file)
    {
        var path = Path.GetFullPath(Path.Combine(folder, file));
        if (!path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal) || new FileInfo(path).LinkTarget is not null)
        {
            throw Invalid(path);
        }

        return path;
    }

    private static D365Exception Invalid(string path) => new(McpErrorKeys.ScreenshotPathInvalid, new TranslationArgument("path", path));
}

/// <summary>Reads <c>HEAD</c> of a git working tree, including linked worktrees and packed references.</summary>
internal static class GitHead
{
    private const string RefPrefix = "ref: ";

    /// <summary>Reads the commit of HEAD.</summary>
    /// <param name="root">The working tree root.</param>
    /// <returns>The commit id, or null.</returns>
    public static string? Read(string root)
    {
        var gitDirectory = GitDirectory(Path.Combine(root, ".git"));
        if (gitDirectory is null || !File.Exists(Path.Combine(gitDirectory, "HEAD")))
        {
            return null;
        }

        var head = File.ReadAllText(Path.Combine(gitDirectory, "HEAD")).Trim();
        if (!head.StartsWith(RefPrefix, StringComparison.Ordinal))
        {
            return head;
        }

        var reference = head[RefPrefix.Length..];
        var common = CommonDirectory(gitDirectory);
        return Loose(gitDirectory, reference) ?? Loose(common, reference) ?? Packed(common, reference);
    }

    private static string? GitDirectory(string dotGit)
    {
        if (Directory.Exists(dotGit))
        {
            return dotGit;
        }

        if (!File.Exists(dotGit))
        {
            return null;
        }

        var text = File.ReadAllText(dotGit).Trim();
        const string prefix = "gitdir: ";
        return text.StartsWith(prefix, StringComparison.Ordinal)
            ? Path.GetFullPath(text[prefix.Length..], Path.GetDirectoryName(dotGit)!)
            : null;
    }

    private static string CommonDirectory(string gitDirectory)
    {
        var file = Path.Combine(gitDirectory, "commondir");
        return File.Exists(file) ? Path.GetFullPath(File.ReadAllText(file).Trim(), gitDirectory) : gitDirectory;
    }

    private static string? Loose(string directory, string reference)
    {
        var file = Path.Combine(directory, reference);
        return File.Exists(file) ? File.ReadAllText(file).Trim() : null;
    }

    private static string? Packed(string directory, string reference)
    {
        var file = Path.Combine(directory, "packed-refs");
        return File.Exists(file)
            ? File.ReadLines(file).Select(line => line.Split(' ', 2)).FirstOrDefault(parts => parts.Length == 2 && parts[1] == reference)?[0]
            : null;
    }
}
