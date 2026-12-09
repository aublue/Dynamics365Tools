// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using D365Tools.Generators.I18n;

namespace D365Tools.Generators.Modules;

/// <summary>The keys arranged by segment: inner nodes are groups, leaves carry a key.</summary>
public sealed class KeyTree
{
    private readonly SortedDictionary<string, KeyTree> _children = new(StringComparer.Ordinal);

    private KeyTree(string path)
    {
        Path = path;
    }

    /// <summary>Gets the last segment of <see cref="Path"/>; empty for the root.</summary>
    public string Segment => Path[(Path.LastIndexOf('.') + 1)..];

    /// <summary>Gets the dot-joined segments from the root to this node; empty for the root.</summary>
    public string Path { get; }

    /// <summary>Gets the key of a leaf, or <see langword="null"/> for a group.</summary>
    public TextKey? Key { get; private set; }

    /// <summary>Gets the child nodes, sorted ordinally by segment.</summary>
    public IEnumerable<KeyTree> Children => _children.Values;

    /// <summary>Builds the tree.</summary>
    /// <param name="keys">Valid keys: no key is also a group.</param>
    /// <returns>The root node.</returns>
    public static KeyTree Build(IEnumerable<TextKey> keys)
    {
        var root = new KeyTree(string.Empty);
        foreach (var key in keys)
        {
            var node = root;
            foreach (var segment in key.Segments)
            {
                node = node.Child(segment);
            }

            node.Key = key;
        }

        return root;
    }

    private KeyTree Child(string segment)
    {
        if (!_children.TryGetValue(segment, out var child))
        {
            child = new KeyTree(Path.Length == 0 ? segment : Path + "." + segment);
            _children.Add(segment, child);
        }

        return child;
    }
}
