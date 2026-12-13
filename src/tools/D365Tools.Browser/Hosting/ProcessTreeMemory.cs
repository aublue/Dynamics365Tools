// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace D365Tools.Browser.Hosting;

/// <summary>Measures the memory of the processes a process started (the Playwright driver and Firefox).</summary>
public interface IProcessMemory
{
    /// <summary>Returns the resident memory of all descendants of a process.</summary>
    /// <param name="processId">The process.</param>
    /// <returns>The bytes, or null when the platform cannot tell.</returns>
    long? DescendantBytes(int processId);
}

/// <summary>
/// Reads the process table of Linux (<c>/proc/&lt;pid&gt;/stat</c>: parent and resident pages). Other platforms have
/// no such folder and report nothing, so the memory limit is not enforced there.
/// </summary>
internal sealed class ProcessTreeMemory : IProcessMemory
{
    // Fields after the command name: state is the first, the parent the second, the resident pages the 22nd.
    private const int ParentField = 1;
    private const int ResidentField = 21;

    private readonly string _root;
    private readonly long _pageSize;

    public ProcessTreeMemory(string root, long pageSize)
    {
        _root = root;
        _pageSize = pageSize;
    }

    /// <summary>Gets the process table of the running system.</summary>
    public static ProcessTreeMemory System { get; } = new("/proc", Environment.SystemPageSize);

    public long? DescendantBytes(int processId)
    {
        if (!Directory.Exists(_root))
        {
            return null;
        }

        var processes = Directory.EnumerateDirectories(_root)
            .Select(Path.GetFileName)
            .Where(name => name!.All(char.IsAsciiDigit))
            .Select(name => Read(name!))
            .OfType<(int Id, int Parent, long Pages)>()
            .ToList();
        var children = processes.ToLookup(process => process.Parent);
        var pending = new Queue<int>([processId]);
        long pages = 0;
        while (pending.TryDequeue(out var parent))
        {
            foreach (var child in children[parent])
            {
                pages += child.Pages;
                pending.Enqueue(child.Id);
            }
        }

        return pages * _pageSize;
    }

    private (int Id, int Parent, long Pages)? Read(string id)
    {
        try
        {
            var text = File.ReadAllText(Path.Combine(_root, id, "stat"));
            var fields = text[(text.LastIndexOf(')') + 2)..].Split(' ');
            return (int.Parse(id, CultureInfo.InvariantCulture), int.Parse(fields[ParentField], CultureInfo.InvariantCulture), long.Parse(fields[ResidentField], CultureInfo.InvariantCulture));
        }
        catch (IOException)
        // Stryker disable once Block : the removed block returns the default, which is the same null.
        {
            // The process ended between listing and reading.
            return null;
        }
    }
}
