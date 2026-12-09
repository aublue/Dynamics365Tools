// SPDX-License-Identifier: MIT

using System;
using System.Text;

namespace D365Tools.Runtime.I18n;

/// <summary>
/// Replaces <c>{name}</c> placeholders in a template. <c>{{</c> and <c>}}</c> produce literal braces. A placeholder
/// without a matching argument, and any brace that does not start a valid placeholder, is kept as written.
/// </summary>
public static class TemplateFormatter
{
    /// <summary>Formats <paramref name="template"/> with <paramref name="arguments"/>.</summary>
    /// <param name="template">The template.</param>
    /// <param name="arguments">The placeholder values.</param>
    /// <param name="formatProvider">Formats numbers and dates, for example <c>CultureInfo.InvariantCulture</c>.</param>
    /// <returns>The formatted text.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static string Format(string template, TranslationArguments arguments, IFormatProvider formatProvider)
    {
        var context = new Context(
            template ?? throw new ArgumentNullException(nameof(template)),
            arguments ?? throw new ArgumentNullException(nameof(arguments)),
            formatProvider ?? throw new ArgumentNullException(nameof(formatProvider)));
        var index = 0;
        while (index < template.Length)
        {
            index = AppendNext(context, index);
        }

        return context.Output.ToString();
    }

    private static int AppendNext(Context context, int index)
    {
        var character = context.Template[index];
        if (IsDoubledBrace(context.Template, index, character))
        {
            context.Output.Append(character);
            return index + 2;
        }

        if (character == '{')
        {
            return AppendPlaceholder(context, index);
        }

        context.Output.Append(character);
        return index + 1;
    }

    private static bool IsDoubledBrace(string template, int index, char character) =>
        character is '{' or '}' && index + 1 < template.Length && template[index + 1] == character;

    private static int AppendPlaceholder(Context context, int start)
    {
        var nameStart = start + 1;
        var end = FindNameEnd(context.Template, nameStart);
        var isClosed = end < context.Template.Length && context.Template[end] == '}';
        // An empty name never matches, because argument names cannot be empty.
        var name = context.Template.Substring(nameStart, end - nameStart);
        if (isClosed && context.Arguments.TryGetValue(name, out var value))
        {
            context.Output.Append(ValueFormatter.Format(value, context.FormatProvider));
            return end + 1;
        }

        context.Output.Append('{');
        return nameStart;
    }

    private static int FindNameEnd(string template, int index)
    {
        while (index < template.Length && PlaceholderName.IsNameCharacter(template[index]))
        {
            index++;
        }

        return index;
    }

    private sealed class Context(string template, TranslationArguments arguments, IFormatProvider formatProvider)
    {
        public string Template { get; } = template;

        public TranslationArguments Arguments { get; } = arguments;

        public IFormatProvider FormatProvider { get; } = formatProvider;

        public StringBuilder Output { get; } = new(template.Length);
    }
}
