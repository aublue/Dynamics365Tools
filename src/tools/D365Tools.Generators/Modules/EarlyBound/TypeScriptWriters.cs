// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using D365Tools.Generators.Metadata;
using D365Tools.Generators.Metadata.Rules;
using D365Tools.Generators.Output;

namespace D365Tools.Generators.Modules.EarlyBound;

/// <summary>The Xrm and JSON types of columns and controls in generated TypeScript.</summary>
internal static class TypeScriptTypes
{
    private static readonly Dictionary<AttributeType, string> Attributes = new()
    {
        [AttributeType.Text] = "Xrm.Attributes.StringAttribute",
        [AttributeType.Memo] = "Xrm.Attributes.StringAttribute",
        [AttributeType.WholeNumber] = "Xrm.Attributes.NumberAttribute",
        [AttributeType.BigInt] = "Xrm.Attributes.NumberAttribute",
        [AttributeType.DecimalNumber] = "Xrm.Attributes.NumberAttribute",
        [AttributeType.FloatingPoint] = "Xrm.Attributes.NumberAttribute",
        [AttributeType.Money] = "Xrm.Attributes.NumberAttribute",
        [AttributeType.Boolean] = "Xrm.Attributes.BooleanAttribute",
        [AttributeType.DateTime] = "Xrm.Attributes.DateAttribute",
        [AttributeType.Lookup] = "Xrm.Attributes.LookupAttribute",
        [AttributeType.Customer] = "Xrm.Attributes.LookupAttribute",
        [AttributeType.Owner] = "Xrm.Attributes.LookupAttribute",
        [AttributeType.Picklist] = "Xrm.Attributes.OptionSetAttribute",
        [AttributeType.State] = "Xrm.Attributes.OptionSetAttribute",
        [AttributeType.Status] = "Xrm.Attributes.OptionSetAttribute",
        [AttributeType.MultiSelect] = "Xrm.Attributes.MultiSelectOptionSetAttribute",
        [AttributeType.UniqueIdentifier] = "Xrm.Attributes.Attribute",
        [AttributeType.Image] = "Xrm.Attributes.Attribute",
        [AttributeType.File] = "Xrm.Attributes.Attribute",
    };

    private static readonly Dictionary<AttributeType, string> Controls = new()
    {
        [AttributeType.Text] = "Xrm.Controls.StringControl",
        [AttributeType.Memo] = "Xrm.Controls.StringControl",
        [AttributeType.WholeNumber] = "Xrm.Controls.NumberControl",
        [AttributeType.BigInt] = "Xrm.Controls.NumberControl",
        [AttributeType.DecimalNumber] = "Xrm.Controls.NumberControl",
        [AttributeType.FloatingPoint] = "Xrm.Controls.NumberControl",
        [AttributeType.Money] = "Xrm.Controls.NumberControl",
        [AttributeType.Boolean] = "Xrm.Controls.BooleanControl",
        [AttributeType.DateTime] = "Xrm.Controls.DateControl",
        [AttributeType.Lookup] = "Xrm.Controls.LookupControl",
        [AttributeType.Customer] = "Xrm.Controls.LookupControl",
        [AttributeType.Owner] = "Xrm.Controls.LookupControl",
        [AttributeType.Picklist] = "Xrm.Controls.OptionSetControl",
        [AttributeType.State] = "Xrm.Controls.OptionSetControl",
        [AttributeType.Status] = "Xrm.Controls.OptionSetControl",
        [AttributeType.MultiSelect] = "Xrm.Controls.MultiSelectOptionSetControl",
        [AttributeType.UniqueIdentifier] = "Xrm.Controls.StandardControl",
        [AttributeType.Image] = "Xrm.Controls.StandardControl",
        [AttributeType.File] = "Xrm.Controls.StandardControl",
    };

    private static readonly Dictionary<FormControlKind, string> Unbound = new()
    {
        [FormControlKind.Subgrid] = "Xrm.Controls.GridControl",
        [FormControlKind.WebResource] = "Xrm.Controls.FramedControl",
        [FormControlKind.Iframe] = "Xrm.Controls.IframeControl",
        [FormControlKind.QuickView] = "Xrm.Controls.QuickFormControl",
        [FormControlKind.Other] = "Xrm.Controls.Control",
    };

    // Choices other than multi-select use their enum type in rows; multi-select values arrive as "1,2".
    private static readonly Dictionary<AttributeType, string> Json = new()
    {
        [AttributeType.WholeNumber] = "number",
        [AttributeType.BigInt] = "number",
        [AttributeType.DecimalNumber] = "number",
        [AttributeType.FloatingPoint] = "number",
        [AttributeType.Money] = "number",
        [AttributeType.Boolean] = "boolean",
    };

    /// <summary>The form attribute type of a column, with the choice enum as type argument.</summary>
    public static string Attribute(PropertyPlan property) =>
        Attributes[property.Attribute.Type] + (property.Enum is { } enumPlan ? $"<{enumPlan.Name}>" : string.Empty);

    /// <summary>The control type of a form control.</summary>
    public static string Control(FormControlMetadata control, IReadOnlyDictionary<string, PropertyPlan> columns) =>
        control.Column is { } column ? Controls[columns[column].Attribute.Type] : Unbound[control.Kind!.Value];

    /// <summary>The Web API property of a column: lookups appear as <c>_&lt;column&gt;_value</c>.</summary>
    public static string RowProperty(AttributeMetadata attribute) =>
        AttributeKinds.IsLookup(attribute.Type) ? $"_{attribute.LogicalName}_value" : attribute.LogicalName;

    /// <summary>The JSON type of a column value in a Web API row; texts, dates, ids and files are strings.</summary>
    public static string RowType(PropertyPlan property) =>
        property.Enum is { } enumPlan && property.Attribute.Type != AttributeType.MultiSelect
            ? enumPlan.Name
            : Json.GetValueOrDefault(property.Attribute.Type, "string");
}

/// <summary>Writes the module of a choice: an <c>as const</c> object and the union type of its values.</summary>
internal static class TypeScriptChoiceWriter
{
    /// <summary>Returns the content of the module.</summary>
    public static string Write(EnumPlan plan)
    {
        var writer = new CodeWriter(2)
            .Line(TypeScriptNames.Doc(plan.Description))
            .Line($"export const {plan.Name} = {{")
            .Indent();
        foreach (var member in plan.Members)
        {
            writer.Line(TypeScriptNames.Doc(member.Label ?? member.Name))
                .Line($"{member.Name}: {member.Value.ToString(CultureInfo.InvariantCulture)},");
        }

        return writer.Outdent()
            .Line("} as const;")
            .Line()
            .Line(TypeScriptNames.Doc($"A value of {plan.Name}."))
            .Line($"export type {plan.Name} = (typeof {plan.Name})[keyof typeof {plan.Name}];")
            .ToString();
    }
}

/// <summary>Writes the module of a table: names, Web API names, form attribute types and the Web API row type.</summary>
internal sealed class TypeScriptTableWriter
{
    private readonly TypeScriptTablePlan _plan;
    private readonly TableMetadata _table;
    private readonly int _language;
    private readonly CodeWriter _writer = new(2);

    private TypeScriptTableWriter(TypeScriptTablePlan plan, int language)
    {
        _plan = plan;
        _table = plan.Table.Table;
        _language = language;
    }

    /// <summary>Returns the content of the module.</summary>
    public static string Write(TypeScriptTablePlan plan, int language) => new TypeScriptTableWriter(plan, language).Write();

    private string Write()
    {
        var properties = _plan.Table.Properties;
        foreach (var name in properties.Select(property => property.Enum?.Name).OfType<string>().Distinct().Order(StringComparer.Ordinal))
        {
            _writer.Line($"import type {{ {name} }} from \"../optionsets/{name}.ts\";");
        }

        var label = MetadataNames.Label(_table.DisplayName, _language) ?? _table.SchemaName;
        _writer.Line()
            .Line(TypeScriptNames.Doc($"{label} (table {_table.LogicalName})."))
            .Line($"export const {_plan.Table.ClassName} = {{")
            .Indent();
        Constant("The logical name of the table.", "EntityLogicalName", _table.LogicalName);
        Constant("The entity set name of the table in the Web API.", "EntitySetName", _table.EntitySetName);
        Constant("The logical name of the primary key column.", "PrimaryIdAttribute", _table.PrimaryIdAttribute);
        if (_table.PrimaryNameAttribute is { } primaryName)
        {
            Constant("The logical name of the primary name column.", "PrimaryNameAttribute", primaryName);
        }

        Open("Logical names of the columns.", "Fields");
        foreach (var property in properties)
        {
            Constant($"{Label(property)} ({MetadataNames.Json(property.Attribute.Type)}).", property.Name, property.Attribute.LogicalName);
        }

        _writer.Outdent().Line("},");
        WriteNavigationProperties();
        _writer.Outdent().Line("} as const;");
        WriteAttributes();
        WriteRow();
        return _writer.ToString();
    }

    private string Label(PropertyPlan property) =>
        MetadataNames.Label(property.Attribute.DisplayName, _language) ?? property.Attribute.SchemaName;

    private void Constant(string summary, string name, string value) =>
        _writer.Line(TypeScriptNames.Doc(summary)).Line($"{name}: {StringLiteral.Quote(value)},");

    private void Open(string summary, string name) =>
        _writer.Line(TypeScriptNames.Doc(summary)).Line(name + ": {").Indent();

    private void WriteNavigationProperties()
    {
        var relationships = _table.ManyToOne
            .Select(relationship => (relationship.SchemaName, Name: relationship.NavigationProperty ?? relationship.ReferencingAttribute, Summary: $"Many-to-one: {relationship.ReferencingAttribute} references {relationship.ReferencedTable}."))
            .Concat(_table.OneToMany.Select(relationship => (relationship.SchemaName, Name: relationship.NavigationProperty ?? relationship.SchemaName, Summary: $"One-to-many: rows of {relationship.ReferencingTable} reference this table through {relationship.ReferencingAttribute}.")))
            .Concat(_table.ManyToMany.Select(relationship => (relationship.SchemaName, Name: relationship.NavigationProperty ?? relationship.SchemaName, Summary: $"Many-to-many with {relationship.OtherTable} through {relationship.IntersectTable}.")))
            .OrderBy(relationship => relationship.SchemaName, StringComparer.Ordinal)
            .ToArray();
        if (relationships.Length == 0)
        {
            return;
        }

        var names = new NameScope();
        Open("Web API navigation properties of this table, by relationship schema name.", "NavigationProperties");
        foreach (var relationship in relationships)
        {
            Constant(relationship.Summary, names.Claim(CSharpNames.Pascal(relationship.SchemaName)), relationship.Name);
        }

        _writer.Outdent().Line("},");
    }

    private void WriteAttributes()
    {
        _writer.Line()
            .Line(TypeScriptNames.Doc($"Form attribute types of the columns of {_table.LogicalName}, by logical name."))
            .Line($"export interface {_plan.AttributesName} {{")
            .Indent();
        foreach (var property in _plan.Table.Properties)
        {
            _writer.Line($"readonly {property.Attribute.LogicalName}: {TypeScriptTypes.Attribute(property)};");
        }

        _writer.Outdent().Line("}");
    }

    private void WriteRow()
    {
        _writer.Line()
            .Line("/**")
            .Line($" * A row of {_table.LogicalName} as the Web API returns it. Only selected columns are present; lookups")
            .Line(" * appear as _<column>_value with the id of the referenced row, multi-select choices as \"1,2\".")
            .Line(" */")
            .Line($"export interface {_plan.RowName} {{")
            .Indent();
        foreach (var property in _plan.Table.Properties.Where(property => property.Attribute.IsValidForRead))
        {
            var nullable = property.Attribute.LogicalName == _table.PrimaryIdAttribute ? string.Empty : " | null";
            _writer.Line(TypeScriptNames.Doc(Label(property)))
                .Line($"readonly {TypeScriptTypes.RowProperty(property.Attribute)}?: {TypeScriptTypes.RowType(property)}{nullable};");
        }

        _writer.Outdent().Line("}");
    }
}

/// <summary>Writes the module of a form: name constants and the form type of the form runtime.</summary>
internal sealed class TypeScriptFormWriter
{
    private readonly TypeScriptTablePlan _table;
    private readonly TypeScriptFormPlan _plan;
    private readonly FormMetadata _form;
    private readonly Dictionary<string, PropertyPlan> _columns;
    private readonly CodeWriter _writer = new(2);

    private TypeScriptFormWriter(TypeScriptTablePlan table, TypeScriptFormPlan plan)
    {
        _table = table;
        _plan = plan;
        _form = plan.Form;
        _columns = table.Table.Properties.ToDictionary(property => property.Attribute.LogicalName, StringComparer.Ordinal);
    }

    /// <summary>Returns the content of the module.</summary>
    public static string Write(TypeScriptTablePlan table, TypeScriptFormPlan plan) => new TypeScriptFormWriter(table, plan).Write();

    private static string Union(IEnumerable<string> names)
    {
        var literals = names.Distinct().Order(StringComparer.Ordinal).Select(StringLiteral.Quote).ToArray();
        return literals.Length == 0 ? "never" : string.Join(" | ", literals);
    }

    private string Write()
    {
        var type = _form.Type == FormType.Main ? "Main" : "Quick create";
        var controls = _form.Controls.ToArray();
        _writer.Line("import type { FormTypeBase } from \"@d365tools/form-runtime\";")
            .Line($"import type {{ {_table.AttributesName} }} from \"../tables/{_table.Table.ClassName}.ts\";")
            .Line()
            .Line(TypeScriptNames.Doc($"{type} form \"{_form.Name}\" of the table {_table.Table.Table.LogicalName}."))
            .Line($"export const {_plan.Name} = {{")
            .Indent()
            .Line(TypeScriptNames.Doc("The form id."))
            .Line($"FormId: {StringLiteral.Quote(_form.Id)},");
        Names("Names of the tabs.", "Tabs", _form.Tabs.Select(tab => (tab.Name, TypeScriptNames.Member(tab.Name))));
        Names("Names of the sections.", "Sections", _form.Tabs.SelectMany(tab => tab.Sections).Select(section => (section.Name, TypeScriptNames.Member(section.Name))));
        Names("Names of the controls, for getControl.", "Controls", controls.Select(control => (control.Id, ControlMember(control))));
        _writer.Outdent()
            .Line("} as const;")
            .Line()
            .Line(TypeScriptNames.Doc("Names on the form for the form runtime: handler lists accept only these names."))
            .Line($"export interface {_plan.Name} extends FormTypeBase {{")
            .Indent()
            .Line($"readonly attributes: {Union(controls.Select(control => control.Column).OfType<string>())};")
            .Line($"readonly controls: {Union(controls.Select(control => control.Id))};")
            .Line($"readonly lookups: {Union(controls.Where(IsLookup).Select(control => control.Id))};")
            .Line($"readonly tabs: {Union(_form.Tabs.Select(tab => tab.Name))};")
            .Line($"readonly subgrids: {Union(controls.Where(control => control.Kind == FormControlKind.Subgrid).Select(control => control.Id))};")
            .Line($"readonly formContext: {_plan.ContextName};")
            .Outdent()
            .Line("}");
        WriteControls(controls);
        WriteContext();
        return _writer.ToString();
    }

    private bool IsLookup(FormControlMetadata control) =>
        control.Column is { } column && AttributeKinds.IsLookup(_columns[column].Attribute.Type);

    // A control with the name of its column takes the name the column has in Fields.
    private string ControlMember(FormControlMetadata control) =>
        control.Column == control.Id ? _columns[control.Id].Name : TypeScriptNames.Member(control.Id);

    private void Names(string summary, string name, IEnumerable<(string Value, string Member)> entries)
    {
        var members = new NameScope();
        _writer.Line(TypeScriptNames.Doc(summary)).Line(name + ": {").Indent();
        foreach (var (value, member) in entries)
        {
            _writer.Line($"{members.Claim(member)}: {StringLiteral.Quote(value)},");
        }

        _writer.Outdent().Line("},");
    }

    private void WriteControls(IEnumerable<FormControlMetadata> controls)
    {
        _writer.Line()
            .Line(TypeScriptNames.Doc("Control types of the form, by control name."))
            .Line($"export interface {_plan.ControlsName} {{")
            .Indent();
        foreach (var control in controls)
        {
            _writer.Line($"readonly {TypeScriptNames.Key(control.Id)}: {TypeScriptTypes.Control(control, _columns)};");
        }

        _writer.Outdent().Line("}");
    }

    private void WriteContext()
    {
        _writer.Line()
            .Line(TypeScriptNames.Doc("The form context, with getAttribute and getControl limited to the names on the form."))
            .Line($"export interface {_plan.ContextName} extends Omit<Xrm.FormContext, \"getAttribute\" | \"getControl\"> {{")
            .Indent()
            .Line("getAttribute(): Xrm.Attributes.Attribute[];")
            .Line($"getAttribute<TName extends {_plan.Name}[\"attributes\"]>(name: TName): {_table.AttributesName}[TName] | null;")
            .Line("getControl(): Xrm.Controls.Control[];")
            .Line($"getControl<TName extends {_plan.Name}[\"controls\"]>(name: TName): {_plan.ControlsName}[TName] | null;")
            .Outdent()
            .Line("}");
    }
}
