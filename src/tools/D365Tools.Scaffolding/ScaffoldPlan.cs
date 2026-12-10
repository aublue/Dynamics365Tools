// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Scaffolding;

/// <summary>What a planned file operation does.</summary>
public enum FileAction
{
    /// <summary>A new file is written.</summary>
    Create,

    /// <summary>An existing file is changed.</summary>
    Edit,
}

/// <summary>One planned file operation.</summary>
/// <param name="Action">What happens.</param>
/// <param name="Path">The path relative to the project root, with <c>/</c> separators.</param>
/// <param name="Content">The complete new content of the file.</param>
public sealed record FileOperation(FileAction Action, string Path, string Content);

/// <summary>
/// The file operations of one scaffold. Nothing is written while planning, so a dry run shows exactly what a real
/// run does, and a failing plan leaves no half-written result.
/// </summary>
public sealed class ScaffoldPlan
{
    private readonly IProjectFiles _files;
    private readonly List<FileOperation> _operations = [];

    /// <summary>Creates an empty plan.</summary>
    /// <param name="files">The project files, used to refuse overwriting.</param>
    public ScaffoldPlan(IProjectFiles files)
    {
        _files = files;
    }

    /// <summary>Gets the planned operations in the order they were added.</summary>
    public IReadOnlyList<FileOperation> Operations => _operations;

    /// <summary>Plans a new file; a file that exists is never overwritten.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="content">The content.</param>
    public void Create(string path, string content)
    {
        if (_files.Exists(path))
        {
            throw new D365Exception(ScaffoldErrorKeys.FileExists, new TranslationArgument("path", path));
        }

        _operations.Add(new FileOperation(FileAction.Create, path, content));
    }

    /// <summary>Plans a change of an existing file.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="content">The complete new content.</param>
    public void Edit(string path, string content) => _operations.Add(new FileOperation(FileAction.Edit, path, content));

    /// <summary>Writes all operations.</summary>
    public void Apply()
    {
        foreach (var operation in _operations)
        {
            _files.WriteAllText(operation.Path, operation.Content);
        }
    }
}
