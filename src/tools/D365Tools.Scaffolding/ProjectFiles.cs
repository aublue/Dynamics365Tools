// SPDX-License-Identifier: AGPL-3.0-only

using System.IO;
using System.Text;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Scaffolding;

/// <summary>The files of a project, addressed by paths relative to the project root with <c>/</c> separators.</summary>
public interface IProjectFiles
{
    /// <summary>Tells whether a file exists.</summary>
    /// <param name="path">The relative path.</param>
    /// <returns>True when it exists.</returns>
    bool Exists(string path);

    /// <summary>Reads a file as text.</summary>
    /// <param name="path">The relative path.</param>
    /// <returns>The content.</returns>
    string ReadAllText(string path);

    /// <summary>Writes a file, creating its folder. Text is written as UTF-8 without a byte order mark.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="content">The content.</param>
    void WriteAllText(string path, string content);
}

/// <summary>The project files on disk below a root folder.</summary>
public sealed class DiskProjectFiles : IProjectFiles
{
    private readonly string _root;

    /// <summary>Creates the file access.</summary>
    /// <param name="root">The project root.</param>
    public DiskProjectFiles(string root)
    {
        _root = root;
    }

    /// <inheritdoc/>
    public bool Exists(string path) => File.Exists(Full(path));

    /// <inheritdoc/>
    public string ReadAllText(string path) => File.ReadAllText(Full(path));

    /// <inheritdoc/>
    public void WriteAllText(string path, string content)
    {
        var full = Full(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content, new UTF8Encoding(false));
    }

    private string Full(string path) => Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar));
}

/// <summary>Finds the project root: the folder with <c>d365tools.config.json</c>.</summary>
public static class ProjectRoot
{
    /// <summary>The name of the configuration file that marks the root.</summary>
    public const string ConfigFileName = "d365tools.config.json";

    /// <summary>Looks for the configuration file in a folder and its parents, or only in the given root.</summary>
    /// <param name="currentDirectory">The folder to start in.</param>
    /// <param name="explicitRoot">A root given on the command line, or <see langword="null"/> to search upwards.</param>
    /// <returns>The full path of the root.</returns>
    public static string Find(string currentDirectory, string? explicitRoot)
    {
        var start = Path.GetFullPath(explicitRoot ?? currentDirectory);
        for (var directory = start; directory is not null; directory = explicitRoot is null ? Path.GetDirectoryName(directory) : null)
        {
            if (File.Exists(Path.Combine(directory, ConfigFileName)))
            {
                return directory;
            }
        }

        throw new D365Exception(ScaffoldErrorKeys.RootNotFound, new TranslationArgument("path", start));
    }
}
