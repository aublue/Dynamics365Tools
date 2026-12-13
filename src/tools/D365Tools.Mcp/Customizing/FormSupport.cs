// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Mcp.Tools;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using D365Tools.Solutions.Customizing;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Metadata.Query;
using Microsoft.Xrm.Sdk.Query;

namespace D365Tools.Mcp.Customizing;

/// <summary>The form types of <c>systemform.type</c> by name, and the ones the form tools may change.</summary>
internal static class FormTypes
{
    /// <summary>The main form.</summary>
    public const int Main = 2;

    /// <summary>The quick view form.</summary>
    public const int QuickView = 6;

    /// <summary>The quick create form.</summary>
    public const int QuickCreate = 7;

    private static readonly Dictionary<string, int> Codes = new(StringComparer.Ordinal)
    {
        ["dashboard"] = 0,
        ["appointmentBook"] = 1,
        ["main"] = Main,
        ["miniCampaignBO"] = 3,
        ["preview"] = 4,
        ["mobileExpress"] = 5,
        ["quickView"] = QuickView,
        ["quickCreate"] = QuickCreate,
        ["dialog"] = 8,
        ["taskFlow"] = 9,
        ["interactionCentricDashboard"] = 10,
        ["card"] = 11,
        ["mainInteractionCentric"] = 12,
        ["contextualDashboard"] = 13,
        ["other"] = 100,
        ["mainBackup"] = 101,
        ["appointmentBookBackup"] = 102,
        ["powerBIDashboard"] = 103,
    };

    /// <summary>The code of a type name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The code, or null for an unknown name.</returns>
    public static int? Code(string name) => Codes.TryGetValue(name, out var code) ? code : null;

    /// <summary>The name of a type code.</summary>
    /// <param name="code">The code.</param>
    /// <returns>The name, or the code as text.</returns>
    public static string Name(int code) => Codes.FirstOrDefault(pair => pair.Value == code).Key ?? CustomizingSupport.Code(code);

    /// <summary>Returns whether the form tools change forms of a type: main, quick create and quick view forms.</summary>
    /// <param name="code">The type code.</param>
    /// <returns><see langword="true"/> when the type is editable.</returns>
    public static bool IsEditable(int code) => code is Main or QuickCreate or QuickView;
}

/// <summary>A system form (<c>systemform</c>) as the form tools read it.</summary>
/// <param name="Id">The id.</param>
/// <param name="Name">The name in the user's language.</param>
/// <param name="Type">The form type code.</param>
/// <param name="Table">The table it belongs to.</param>
internal sealed record FormRecord(Guid Id, string Name, int Type, string Table)
{
    /// <summary>The table of system forms.</summary>
    public const string Entity = "systemform";

    /// <summary>The solution component type of system forms.</summary>
    public const int ComponentType = 60;

    /// <summary>The primary key column.</summary>
    public const string IdColumn = "formid";

    /// <summary>The form definition column.</summary>
    public const string XmlColumn = "formxml";

    /// <summary>The table column.</summary>
    public const string TableColumn = "objecttypecode";

    /// <summary>The type column.</summary>
    public const string TypeColumn = "type";

    /// <summary>The name column.</summary>
    public const string NameColumn = "name";

    // A form without layout reads as a form without tabs.
    private const string EmptyForm = "<form />";

    /// <summary>The columns the summary needs.</summary>
    public static readonly string[] SummaryColumns =
        [IdColumn, NameColumn, TypeColumn, TableColumn, "description", "isdefault", "formactivationstate", "ismanaged", "iscustomizable"];

    /// <summary>Gets the description in the user's language.</summary>
    public string? Description { get; init; }

    /// <summary>Gets a value indicating whether it is the default form of its type.</summary>
    public bool IsDefault { get; init; }

    /// <summary>Gets a value indicating whether it is active.</summary>
    public bool Active { get; init; }

    /// <summary>Gets a value indicating whether it comes from a managed solution.</summary>
    public bool Managed { get; init; }

    /// <summary>Gets a value indicating whether it may be customized.</summary>
    public bool Customizable { get; init; }

    /// <summary>Gets the form definition, when it was read.</summary>
    public string? Xml { get; init; }

    /// <summary>Reads a form with its definition; the table must be allowed by the access policy.</summary>
    /// <param name="context">The call context.</param>
    /// <param name="id">The id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The form.</returns>
    public static async Task<FormRecord> ReadAsync(ToolContext context, Guid id, CancellationToken cancellationToken)
    {
        var entity = await context.Reader.RetrieveAsync(Entity, id, new ColumnSet([.. SummaryColumns, XmlColumn]), cancellationToken);
        var form = From(entity);
        context.Settings.Access.EnsureTable(form.Table);
        return form with { Xml = entity.GetAttributeValue<string>(XmlColumn) ?? EmptyForm };
    }

    /// <summary>Maps a <c>systemform</c> row.</summary>
    /// <param name="entity">The row.</param>
    /// <returns>The form.</returns>
    public static FormRecord From(Entity entity) => new(
        entity.Id == Guid.Empty ? entity.GetAttributeValue<Guid>(IdColumn) : entity.Id,
        entity.GetAttributeValue<string>(NameColumn) ?? string.Empty,
        entity.GetAttributeValue<OptionSetValue>(TypeColumn)?.Value ?? 0,
        entity.GetAttributeValue<string>(TableColumn) ?? string.Empty)
    {
        Description = entity.GetAttributeValue<string>("description"),
        IsDefault = entity.GetAttributeValue<bool>("isdefault"),
        Active = entity.GetAttributeValue<OptionSetValue>("formactivationstate") is not { Value: 0 },
        Managed = entity.GetAttributeValue<bool>("ismanaged"),
        Customizable = entity.GetAttributeValue<BooleanManagedProperty>("iscustomizable")?.Value != false,
    };

    /// <summary>The summary fields of list and describe.</summary>
    /// <returns>The fields.</returns>
    public JsonObject Summary()
    {
        var summary = new JsonObject
        {
            ["id"] = Id.ToString(),
            ["name"] = Name,
            ["type"] = FormTypes.Name(Type),
            ["isDefault"] = IsDefault,
            ["state"] = Active ? "active" : "inactive",
            ["managed"] = Managed,
            ["customizable"] = Customizable,
        };
        if (!string.IsNullOrEmpty(Description))
        {
            summary["description"] = Description;
        }

        return summary;
    }

    /// <summary>Checks that the tools may change the form: customizable, and a main, quick create or quick view form.</summary>
    /// <returns>The form.</returns>
    public FormRecord EnsureEditable()
    {
        if (!Customizable)
        {
            throw new D365Exception(McpErrorKeys.FormNotCustomizable, new TranslationArgument("form", Name));
        }

        return FormTypes.IsEditable(Type)
            ? this
            : throw new D365Exception(McpErrorKeys.FormTypeNotEditable, new TranslationArgument("form", Name), new TranslationArgument("type", FormTypes.Name(Type)));
    }
}

/// <summary>The metadata and requests of the form tools.</summary>
internal static class FormSupport
{
    /// <summary>The argument that names a form by id.</summary>
    public const string FormArgument = "form";

    private static readonly HashSet<string> RequiredLevels = [nameof(AttributeRequiredLevel.ApplicationRequired), nameof(AttributeRequiredLevel.SystemRequired)];

    /// <summary>
    /// Reads the columns of a table with their type, format, required level, form flag and display names in one
    /// <c>RetrieveMetadataChanges</c> call.
    /// </summary>
    /// <param name="context">The call context.</param>
    /// <param name="table">The table.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The columns by logical name.</returns>
    public static async Task<IReadOnlyDictionary<string, FormColumn>> ColumnsAsync(ToolContext context, string table, CancellationToken cancellationToken)
    {
        var response = (RetrieveMetadataChangesResponse)await context.Reader.RetrieveMetadataChangesAsync(ColumnsRequest(table), cancellationToken);
        return (response.EntityMetadata.FirstOrDefault()?.Attributes ?? [])
            .Select(Column)
            .ToDictionary(column => column.Name, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The metadata request of <see cref="ColumnsAsync"/>.</summary>
    /// <param name="table">The table.</param>
    /// <returns>The request.</returns>
    internal static RetrieveMetadataChangesRequest ColumnsRequest(string table)
    {
        var criteria = new MetadataFilterExpression(LogicalOperator.And);
        criteria.Conditions.Add(new MetadataConditionExpression(nameof(EntityMetadata.LogicalName), MetadataConditionOperator.Equals, table.ToLowerInvariant()));
        return new RetrieveMetadataChangesRequest
        {
            Query = new EntityQueryExpression
            {
                Criteria = criteria,
                Properties = new MetadataPropertiesExpression(nameof(EntityMetadata.LogicalName), nameof(EntityMetadata.Attributes)),
                AttributeQuery = new AttributeQueryExpression
                {
                    Properties = new MetadataPropertiesExpression(
                        nameof(AttributeMetadata.LogicalName),
                        nameof(AttributeMetadata.AttributeType),
                        nameof(AttributeMetadata.AttributeTypeName),
                        nameof(AttributeMetadata.RequiredLevel),
                        nameof(AttributeMetadata.IsValidForForm),
                        nameof(AttributeMetadata.DisplayName),
                        nameof(StringAttributeMetadata.Format)),
                },
            },
        };
    }

    /// <summary>Maps a column definition.</summary>
    /// <param name="attribute">The definition.</param>
    /// <returns>The column.</returns>
    internal static FormColumn Column(AttributeMetadata attribute) => new(
        attribute.LogicalName,
        Type(attribute),
        Format(attribute),
        attribute.RequiredLevel?.Value is { } level && RequiredLevels.Contains(level.ToString()),
        attribute.IsValidForForm ?? true,
        (attribute.DisplayName?.LocalizedLabels ?? []).ToDictionary(label => label.LanguageCode, label => label.Label));

    /// <summary>The required columns.</summary>
    /// <param name="columns">The columns.</param>
    /// <returns>Their names.</returns>
    public static IReadOnlySet<string> Required(IReadOnlyDictionary<string, FormColumn> columns) =>
        new HashSet<string>(columns.Values.Where(column => column.Required).Select(column => column.Name), StringComparer.OrdinalIgnoreCase);

    /// <summary>Adds a form to the developer solution (nothing happens when it is in it already).</summary>
    /// <param name="writer">The write operations.</param>
    /// <param name="id">The form id.</param>
    /// <param name="solution">The solution unique name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task.</returns>
    public static Task AddToSolutionAsync(IDataverseWriter writer, Guid id, string solution, CancellationToken cancellationToken) =>
        writer.ExecuteAsync(
            new AddSolutionComponentRequest { ComponentId = id, ComponentType = FormRecord.ComponentType, SolutionUniqueName = solution, AddRequiredComponents = false },
            cancellationToken);

    // Multi-select choices are virtual columns with their own type name.
    private static string Type(AttributeMetadata attribute) =>
        attribute.AttributeTypeName?.Value == "MultiSelectPicklistType" ? "MultiSelectPicklist" : attribute.AttributeType?.ToString() ?? string.Empty;

    private static string? Format(AttributeMetadata attribute) => attribute switch
    {
        StringAttributeMetadata text => text.Format?.ToString(),
        IntegerAttributeMetadata number => number.Format?.ToString(),
        _ => null,
    };
}
