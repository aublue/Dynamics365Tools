// SPDX-License-Identifier: AGPL-3.0-only

using System.Text;

namespace D365Tools.Generators.Output;

/// <summary>Builds brace-delimited source text with LF line endings and space indentation.</summary>
public sealed class CodeWriter
{
    private readonly StringBuilder _builder = new(GeneratedHeader.Text);
    private readonly int _indentSize;
    private int _depth;

    /// <summary>Creates a writer that starts with the generated-file header.</summary>
    /// <param name="indentSize">Spaces per indentation level.</param>
    public CodeWriter(int indentSize)
    {
        _indentSize = indentSize;
    }

    /// <summary>Writes one line at the current indentation; an empty line has no indentation.</summary>
    /// <param name="text">The line content.</param>
    /// <returns>The writer.</returns>
    public CodeWriter Line(string text = "")
    {
        if (text.Length > 0)
        {
            _builder.Append(' ', _depth * _indentSize).Append(text);
        }

        _builder.Append('\n');
        return this;
    }

    /// <summary>Indents the following lines by one level.</summary>
    /// <returns>The writer.</returns>
    public CodeWriter Indent()
    {
        _depth++;
        return this;
    }

    /// <summary>Outdents the following lines by one level.</summary>
    /// <returns>The writer.</returns>
    public CodeWriter Outdent()
    {
        _depth--;
        return this;
    }

    /// <summary>Writes a line followed by a line with <c>{</c>, then indents.</summary>
    /// <param name="text">The line before the brace, for example a class declaration.</param>
    /// <returns>The writer.</returns>
    public CodeWriter Open(string text)
    {
        return Line(text).Line("{").Indent();
    }

    /// <summary>Outdents and writes <c>}</c> followed by <paramref name="suffix"/>.</summary>
    /// <param name="suffix">Text after the brace, for example <c>;</c>.</param>
    /// <returns>The writer.</returns>
    public CodeWriter Close(string suffix = "")
    {
        return Outdent().Line("}" + suffix);
    }

    /// <inheritdoc/>
    public override string ToString() => _builder.ToString();
}
