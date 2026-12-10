// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using D365Tools.Generators.Metadata;

namespace D365Tools.Generators.Modules.EarlyBound;

/// <summary>A generated form module: the constant and form type name and the names of its helper types.</summary>
internal sealed record TypeScriptFormPlan(FormMetadata Form, string Name, string ControlsName, string ContextName);

/// <summary>A generated table module with the names of its types and the modules of its forms.</summary>
internal sealed record TypeScriptTablePlan(TablePlan Table, string AttributesName, string RowName, IReadOnlyList<TypeScriptFormPlan> Forms);

/// <summary>
/// Assigns the TypeScript names that the C# plan does not have. They are claimed after every C# type name, table
/// by table, so the index module exports each name once and the same snapshot always yields the same names.
/// </summary>
internal static class TypeScriptPlanBuilder
{
    /// <summary>Builds the plan.</summary>
    /// <param name="plan">The C# plan whose names the TypeScript output shares.</param>
    public static IReadOnlyList<TypeScriptTablePlan> Build(EarlyBoundPlan plan)
    {
        var types = new NameScope([.. plan.Tables.Select(table => table.ClassName), .. plan.Enums.Select(enumPlan => enumPlan.Name)]);
        return plan.Tables
            .Select(table => new TypeScriptTablePlan(
                table,
                types.Claim(table.ClassName + "Attributes"),
                types.Claim(table.ClassName + "Row"),
                table.Table.Forms.Select(form => Form(types, table.ClassName, form)).ToArray()))
            .ToArray();
    }

    /// <summary>
    /// Names a form after its table, its name and its type: the main form "Account" of the table account becomes
    /// <c>AccountMainForm</c>, the quick create form "Account Quick Create" <c>AccountQuickCreateForm</c>. A leading
    /// table name and a trailing type name in the form name are not repeated.
    /// </summary>
    internal static string FormName(string className, FormMetadata form)
    {
        var words = TypeScriptNames.Words(form.Name);
        var rest = string.Concat(words.Count > 0 && words[0] == className ? words.Skip(1) : words);
        var type = form.Type == FormType.Main ? "Main" : "QuickCreate";
        return className + rest + (rest.EndsWith(type, StringComparison.Ordinal) ? string.Empty : type) + "Form";
    }

    private static TypeScriptFormPlan Form(NameScope types, string className, FormMetadata form)
    {
        var name = types.Claim(FormName(className, form));
        return new TypeScriptFormPlan(form, name, types.Claim(name + "Controls"), types.Claim(name + "Context"));
    }
}

/// <summary>TypeScript identifiers, property keys and comments.</summary>
internal static partial class TypeScriptNames
{
    /// <summary>Returns the Pascal-case words of a name or label: letters and digits, split at everything else.</summary>
    public static IReadOnlyList<string> Words(string text) =>
        NonWord().Split(text).Where(word => word.Length > 0).Select(CSharpNames.Pascal).ToArray();

    /// <summary>
    /// Turns a form element name into a property name: characters other than ASCII letters, digits and <c>_</c>
    /// become <c>_</c>, the first letter is upper-cased and a leading digit gets a <c>_</c> prefix.
    /// </summary>
    public static string Member(string name)
    {
        var identifier = CSharpNames.Pascal(NonIdentifier().Replace(name, "_"));
        return char.IsAsciiDigit(identifier[0]) ? "_" + identifier : identifier;
    }

    /// <summary>Returns the name as a property key: unquoted when it is an identifier, quoted otherwise.</summary>
    public static string Key(string name) => Identifier().IsMatch(name) ? name : Output.StringLiteral.Quote(name);

    /// <summary>Returns a one-line documentation comment.</summary>
    public static string Doc(string text) => "/** " + text.Replace("*/", "*\\/", StringComparison.Ordinal).ReplaceLineEndings(" ") + " */";

    [GeneratedRegex(@"[^\p{L}\p{Nd}]+", RegexOptions.None, 1000)]
    private static partial Regex NonWord();

    [GeneratedRegex("[^A-Za-z0-9_]", RegexOptions.None, 1000)]
    private static partial Regex NonIdentifier();

    [GeneratedRegex(@"^[A-Za-z_$][A-Za-z0-9_$]*\z", RegexOptions.None, 1000)]
    private static partial Regex Identifier();
}
