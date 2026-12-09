// SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Text;

namespace D365Tools.Generators.Output;

/// <summary>
/// Double-quoted string literals that are valid in both C# and TypeScript. Backslash, quote and control
/// characters are escaped, as are the line and paragraph separators that C# does not allow in a literal.
/// </summary>
public static class StringLiteral
{
    /// <summary>Returns the quoted literal.</summary>
    /// <param name="value">The text.</param>
    /// <returns>The literal, including the quotes.</returns>
    public static string Quote(string value)
    {
        var builder = new StringBuilder().Append('"');
        foreach (var character in value)
        {
            builder.Append(Escape(character));
        }

        return builder.Append('"').ToString();
    }

    private static string Escape(char character) => character switch
    {
        '\\' => @"\\",
        '"' => "\\\"",
        '\n' => @"\n",
        '\r' => @"\r",
        '\t' => @"\t",
        < ' ' or '\u2028' or '\u2029' => @"\u" + ((int)character).ToString("x4", CultureInfo.InvariantCulture),
        _ => character.ToString(),
    };
}
