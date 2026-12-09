// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Generators.Metadata;
using D365Tools.Generators.Output;

namespace D365Tools.Generators.Modules.EarlyBound;

/// <summary>Writes the request and response classes of one custom API.</summary>
internal static class MessageWriter
{
    private static readonly Dictionary<CustomApiFieldType, (string Type, bool IsValueType)> ClrTypes = new()
    {
        [CustomApiFieldType.Boolean] = ("bool", true),
        [CustomApiFieldType.DateTime] = ("global::System.DateTime", true),
        [CustomApiFieldType.DecimalNumber] = ("decimal", true),
        [CustomApiFieldType.Entity] = (Sdk.Namespace + "Entity", false),
        [CustomApiFieldType.EntityCollection] = (Sdk.Namespace + "EntityCollection", false),
        [CustomApiFieldType.EntityReference] = (Sdk.Namespace + "EntityReference", false),
        [CustomApiFieldType.FloatingPoint] = ("double", true),
        [CustomApiFieldType.WholeNumber] = ("int", true),
        [CustomApiFieldType.Money] = (Sdk.Namespace + "Money", false),
        [CustomApiFieldType.Picklist] = (Sdk.Namespace + "OptionSetValue", false),
        [CustomApiFieldType.Text] = ("string", false),
        [CustomApiFieldType.StringArray] = ("string[]", false),
        [CustomApiFieldType.UniqueIdentifier] = (Sdk.Guid, true),
    };

    private static readonly string[] ReservedRequestMembers = ["Parameters", "RequestName", "RequestId", "ExtensionData", "Item", "ParameterNames", "MessageName"];
    private static readonly string[] ReservedResponseMembers = ["Results", "ResponseName", "ExtensionData", "Item", "ResultNames"];

    /// <summary>Returns the content of the file for a custom API.</summary>
    /// <param name="plan">The custom API with its C# names.</param>
    /// <param name="namespaceName">The namespace of the generated types.</param>
    public static string Write(MessagePlan plan, string namespaceName)
    {
        var api = plan.Api;
        var kind = api.IsFunction ? "function" : "action";
        var binding = api.BoundTable is null ? "unbound " + kind : $"{kind} bound to {MetadataNames.Json(api.BindingType)} <c>{api.BoundTable}</c>";
        var writer = new CodeWriter(4).Open("namespace " + namespaceName);
        OpenClass(writer, api, $"Request of the custom API <c>{api.UniqueName}</c> ({binding}).", "RequestProxy(MessageName)", plan.RequestName, "OrganizationRequest");
        writer.Line("/// <summary>The message name.</summary>")
            .Line($"public const string MessageName = {StringLiteral.Quote(api.UniqueName)};")
            .Line()
            .Line("/// <summary>Creates the request.</summary>")
            .Open($"public {plan.RequestName}()")
            .Line("RequestName = MessageName;")
            .Close();
        WriteMembers(writer, Named(RequestFields(api), [plan.RequestName, .. ReservedRequestMembers]), "ParameterNames", "Parameters", isRequest: true);
        writer.Close().Line();
        OpenClass(writer, api, $"Response of the custom API <c>{api.UniqueName}</c>.", $"ResponseProxy({plan.RequestName}.MessageName)", plan.ResponseName, "OrganizationResponse");
        WriteMembers(writer, Named(Sorted(api.ResponseProperties), [plan.ResponseName, .. ReservedResponseMembers]), "ResultNames", "Results", isRequest: false);
        return writer.Close().Close().ToString();
    }

    private static void OpenClass(CodeWriter writer, CustomApiMetadata api, string summary, string proxy, string name, string baseType)
    {
        var prefix = api.UniqueName.Split('_')[0];
        writer.Line($"/// <summary>{summary}</summary>")
            .Line(Sdk.GeneratedCode)
            .Line($"[{Sdk.DataContract}(Namespace = \"http://schemas.microsoft.com/xrm/2011/{prefix}/\")]")
            .Line($"[{Sdk.Namespace}Client.{proxy}]")
            .Open($"public partial class {name} : {Sdk.Namespace}{baseType}");
    }

    private static IEnumerable<CustomApiField> Sorted(IEnumerable<CustomApiField> fields) =>
        fields.OrderBy(field => field.UniqueName, StringComparer.Ordinal);

    private static IEnumerable<CustomApiField> RequestFields(CustomApiMetadata api)
    {
        var target = new CustomApiField { UniqueName = "Target", Type = CustomApiFieldType.EntityReference, Table = api.BoundTable };
        return api.BindingType == CustomApiBinding.Entity ? Sorted(api.RequestParameters).Prepend(target) : Sorted(api.RequestParameters);
    }

    private static (CustomApiField Field, string Name)[] Named(IEnumerable<CustomApiField> fields, string[] reserved)
    {
        var names = new NameScope(reserved);
        return fields.Select(field => (field, names.Claim(CSharpNames.Pascal(field.UniqueName)))).ToArray();
    }

    private static void WriteMembers(CodeWriter writer, (CustomApiField Field, string Name)[] fields, string namesClass, string collection, bool isRequest)
    {
        if (fields.Length == 0)
        {
            return;
        }

        if (isRequest)
        {
            writer.Line();
        }

        writer.Line($"/// <summary>Names of the entries in <see cref=\"{collection}\"/>.</summary>")
            .Open("public static class " + namesClass);
        foreach (var (field, name) in fields)
        {
            writer.Line($"public const string {name} = {StringLiteral.Quote(field.UniqueName)};");
        }

        writer.Close();
        foreach (var (field, name) in fields)
        {
            WriteProperty(writer, field, name, namesClass, collection, isRequest);
        }
    }

    private static void WriteProperty(CodeWriter writer, CustomApiField field, string name, string namesClass, string collection, bool isRequest)
    {
        var (clrType, isValueType) = ClrTypes[field.Type];
        var type = isValueType && (field.IsOptional || !isRequest) ? clrType + "?" : clrType;
        var entry = $"{collection}[{namesClass}.{name}]";
        writer.Line()
            .Line($"/// <summary>{Summary(field, isRequest)}</summary>")
            .Open($"public {type} {name}")
            .Line($"get {{ return {collection}.Contains({namesClass}.{name}) ? ({type}){entry} : default({type}); }}");
        if (isRequest)
        {
            writer.Line($"set {{ {entry} = value; }}");
        }

        writer.Close();
    }

    private static string Summary(CustomApiField field, bool isRequest)
    {
        var kind = (isRequest, field.IsOptional) switch
        {
            (false, _) => "Response property",
            (true, true) => "Optional request parameter",
            _ => "Required request parameter",
        };
        var table = field.Table is null ? string.Empty : $" of table <c>{field.Table}</c>";
        return $"{kind} <c>{field.UniqueName}</c>, type {MetadataNames.Json(field.Type)}{table}.";
    }
}
