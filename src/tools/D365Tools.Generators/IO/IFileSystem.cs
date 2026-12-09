// SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Generic;

namespace D365Tools.Generators.IO;

/// <summary>The file operations the generators need. All paths are absolute.</summary>
public interface IFileSystem
{
    /// <summary>Checks whether a file exists.</summary>
    /// <param name="path">The file path.</param>
    /// <returns><see langword="true"/> when the file exists.</returns>
    bool FileExists(string path);

    /// <summary>Reads a UTF-8 text file exactly: a byte order mark is kept as U+FEFF, line endings stay as they are.</summary>
    /// <param name="path">The file path.</param>
    /// <returns>The content.</returns>
    string ReadAllText(string path);

    /// <summary>Writes a text file as UTF-8 without byte order mark, creating missing directories.</summary>
    /// <param name="path">The file path.</param>
    /// <param name="content">The content, written exactly as given.</param>
    void WriteAllText(string path, string content);

    /// <summary>Deletes a file.</summary>
    /// <param name="path">The file path.</param>
    void DeleteFile(string path);

    /// <summary>Lists all files below a directory, recursively; empty when the directory does not exist.</summary>
    /// <param name="directory">The directory path.</param>
    /// <returns>The absolute file paths.</returns>
    IEnumerable<string> EnumerateFiles(string directory);
}
