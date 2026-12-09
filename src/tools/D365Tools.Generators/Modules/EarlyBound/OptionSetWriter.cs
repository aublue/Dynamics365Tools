// SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using D365Tools.Generators.Output;

namespace D365Tools.Generators.Modules.EarlyBound;

/// <summary>
/// Writes the enum of a choice and its converter. The converter maps with a <c>switch</c>, so generated code
/// needs no reflection, and it never produces an enum value that the enum does not define.
/// </summary>
internal static class OptionSetWriter
{
    private const string Value = Sdk.Namespace + "OptionSetValue";
    private const string Collection = Sdk.Namespace + "OptionSetValueCollection";

    /// <summary>Returns the content of the file for an enum.</summary>
    /// <param name="plan">The enum with its C# names.</param>
    /// <param name="namespaceName">The namespace of the generated types.</param>
    public static string Write(EnumPlan plan, string namespaceName)
    {
        var writer = new CodeWriter(4)
            .Open("namespace " + namespaceName)
            .Line($"/// <summary>{plan.Summary}</summary>")
            .Line(Sdk.GeneratedCode)
            .Open("public enum " + plan.Name);
        foreach (var member in plan.Members)
        {
            writer.Line($"/// <summary>{CSharpNames.Xml(member.Label ?? member.Name)}</summary>")
                .Line($"{member.Name} = {Number(member.Value)},");
        }

        writer.Close()
            .Line()
            .Line($"/// <summary>Converts between <see cref=\"{plan.Name}\"/> and the SDK types of choice columns.</summary>")
            .Line(Sdk.GeneratedCode)
            .Open("public static class " + plan.ConverterName);
        WriteFromValue(writer, plan);
        WriteSingle(writer, plan.Name);
        WriteMultiple(writer, plan.Name);
        return writer.Close().Close().ToString();
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static void WriteFromValue(CodeWriter writer, EnumPlan plan)
    {
        writer.Line("/// <summary>Returns the enum value of an option value, or <see langword=\"null\"/> when the enum does not define it.</summary>")
            .Open($"public static {plan.Name}? FromValue(int value)")
            .Open("switch (value)");
        foreach (var member in plan.Members)
        {
            writer.Line($"case {Number(member.Value)}:")
                .Indent()
                .Line($"return {plan.Name}.{member.Name};")
                .Outdent();
        }

        writer.Line("default:")
            .Indent()
            .Line("return null;")
            .Outdent()
            .Close()
            .Close();
    }

    private static void WriteSingle(CodeWriter writer, string name)
    {
        writer.Line()
            .Line("/// <summary>Returns the enum value of a choice column value; <see langword=\"null\"/> for no value and for unknown options.</summary>")
            .Open($"public static {name}? FromSdk({Value} value)")
            .Open("if (value == null)")
            .Line("return null;")
            .Close()
            .Line()
            .Line("return FromValue(value.Value);")
            .Close()
            .Line()
            .Line("/// <summary>Returns the choice column value of an enum value.</summary>")
            .Open($"public static {Value} ToSdk({name}? value)")
            .Open("if (value == null)")
            .Line("return null;")
            .Close()
            .Line()
            .Line($"return new {Value}((int)value.Value);")
            .Close();
    }

    private static void WriteMultiple(CodeWriter writer, string name)
    {
        writer.Line()
            .Line("/// <summary>Returns the known options of a choices column value; unknown options are left out.</summary>")
            .Open($"public static global::System.Collections.Generic.IReadOnlyList<{name}> FromSdk({Collection} values)")
            .Open("if (values == null)")
            .Line("return null;")
            .Close()
            .Line()
            .Line($"var result = new global::System.Collections.Generic.List<{name}>(values.Count);")
            .Open($"foreach (var item in values)")
            .Line("var known = FromSdk(item);")
            .Open("if (known != null)")
            .Line("result.Add(known.Value);")
            .Close()
            .Close()
            .Line()
            .Line("return result;")
            .Close()
            .Line()
            .Line("/// <summary>Returns the choices column value of a list of enum values.</summary>")
            .Open($"public static {Collection} ToSdk(global::System.Collections.Generic.IEnumerable<{name}> values)")
            .Open("if (values == null)")
            .Line("return null;")
            .Close()
            .Line()
            .Line($"var result = new {Collection}();")
            .Open("foreach (var item in values)")
            .Line($"result.Add(new {Value}((int)item));")
            .Close()
            .Line()
            .Line("return result;")
            .Close();
    }
}
