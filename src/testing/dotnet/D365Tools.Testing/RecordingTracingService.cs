// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Testing;

/// <summary>A tracing service that keeps every trace line, with helpers to assert on them.</summary>
public sealed class RecordingTracingService : ITracingService
{
    private readonly List<string> _lines = new List<string>();

    /// <summary>Gets the recorded lines in order, formatted as the platform would write them.</summary>
    public IReadOnlyList<string> Lines => _lines;

    /// <inheritdoc />
    public void Trace(string format, params object[] args)
    {
        var line = args is { Length: > 0 }
            ? string.Format(CultureInfo.InvariantCulture, format, args)
            : format;
        _lines.Add(line);
    }

    /// <summary>Removes all recorded lines.</summary>
    public void Clear()
    {
        _lines.Clear();
    }

    /// <summary>Returns true when any line contains the text (ordinal comparison).</summary>
    /// <param name="text">The text to look for.</param>
    /// <returns>True when found.</returns>
    public bool Contains(string text)
    {
        return _lines.Any(line => line.Contains(text));
    }

    /// <summary>Fails unless a line contains the text.</summary>
    /// <param name="text">The text to look for.</param>
    /// <exception cref="FakeAssertionException">No line contains the text.</exception>
    public void AssertContains(string text)
    {
        if (!Contains(text))
        {
            throw new FakeAssertionException($"Expected a trace line containing '{text}'. Recorded: {Recorded()}");
        }
    }

    /// <summary>Fails when a line contains the text.</summary>
    /// <param name="text">The text that must not appear.</param>
    /// <exception cref="FakeAssertionException">A line contains the text.</exception>
    public void AssertDoesNotContain(string text)
    {
        if (Contains(text))
        {
            throw new FakeAssertionException($"Expected no trace line containing '{text}'. Recorded: {Recorded()}");
        }
    }

    /// <summary>Fails unless exactly the given number of lines was recorded.</summary>
    /// <param name="expected">The expected number of lines.</param>
    /// <exception cref="FakeAssertionException">The count differs.</exception>
    public void AssertLineCount(int expected)
    {
        if (_lines.Count != expected)
        {
            throw new FakeAssertionException(
                $"Expected {expected} trace lines but found {_lines.Count}. Recorded: {Recorded()}");
        }
    }

    private string Recorded()
    {
        return _lines.Count == 0 ? "(none)" : string.Join(" | ", _lines);
    }
}
