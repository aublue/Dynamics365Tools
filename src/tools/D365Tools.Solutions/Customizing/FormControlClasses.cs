// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;

namespace D365Tools.Solutions.Customizing;

/// <summary>A column as the form tools need it: type, format, requirement and display names.</summary>
/// <param name="Name">The logical name.</param>
/// <param name="Type">The attribute type name (<c>String</c>, <c>Lookup</c>, <c>MultiSelectPicklist</c> ...).</param>
/// <param name="Format">The format (<c>Email</c>, <c>TextArea</c>, <c>Duration</c> ...), if any.</param>
/// <param name="Required">Whether the column is system or business required.</param>
/// <param name="ValidForForm">Whether the column can be placed on a form.</param>
/// <param name="Labels">The display names by language code.</param>
public sealed record FormColumn(string Name, string Type, string? Format, bool Required, bool ValidForForm, IReadOnlyDictionary<int, string> Labels);

/// <summary>The control class ids of form XML (as documented for the form XML schema) and the kinds they stand for.</summary>
public static class FormControlClasses
{
    /// <summary>Single line of text.</summary>
    public const string Text = "{4273EDBD-AC1D-40D3-9FB2-095C621B552D}";

    /// <summary>Multiple lines of text.</summary>
    public const string TextArea = "{E0DECE4B-6FC8-4A8F-A065-082708572369}";

    /// <summary>E-mail address.</summary>
    public const string Email = "{ADA2203E-B4CD-49BE-9DDF-234642B43B52}";

    /// <summary>URL.</summary>
    public const string Url = "{71716B6C-711E-476C-8AB8-5D11542BFB47}";

    /// <summary>Ticker symbol.</summary>
    public const string Ticker = "{1E1FC551-F7A8-43AF-AC34-A8DC35C7B6D4}";

    /// <summary>Whole number.</summary>
    public const string WholeNumber = "{C6D124CA-7EDA-4A60-AEA9-7FB8D318B68F}";

    /// <summary>Duration (whole number).</summary>
    public const string Duration = "{AA987274-CE4E-4271-A803-66164311A958}";

    /// <summary>Time zone (whole number).</summary>
    public const string TimeZone = "{7C624A0B-F59E-493D-9583-638D34759266}";

    /// <summary>Language (whole number).</summary>
    public const string Language = "{671A9387-CA5A-4D1E-8AB7-06E39DDCF6B5}";

    /// <summary>Decimal number.</summary>
    public const string DecimalNumber = "{C3EFE0C3-0EC6-42BE-8349-CBD9079DFD8E}";

    /// <summary>Floating point number.</summary>
    public const string FloatingPoint = "{0D2C745A-E5A8-4C8F-BA63-C6D3BB604660}";

    /// <summary>Currency.</summary>
    public const string Money = "{533B9E00-756B-4312-95A0-DC888637AC78}";

    /// <summary>Date and time.</summary>
    public const string DateTime = "{5B773807-9FB2-42DB-97C3-7A91EFF8ADFF}";

    /// <summary>Two options as radio buttons (what the form designer uses).</summary>
    public const string TwoOptions = "{67FAC785-CD58-4F9F-ABB3-4B7DDC6ED5ED}";

    /// <summary>Two options as check box.</summary>
    public const string CheckBox = "{B0C6723A-8503-4FD7-BB28-C8A06AC933C2}";

    /// <summary>Choice (option set) and status.</summary>
    public const string Picklist = "{3EF39988-22BB-4F0B-BBBE-64B5A3748AEE}";

    /// <summary>Status reason.</summary>
    public const string StatusReason = "{5D68B988-0661-4DB2-BC3E-17598AD3BE6C}";

    /// <summary>Choices (multi-select option set).</summary>
    public const string MultiSelect = "{4AA28AB7-9C13-4F57-A73D-AD894D048B5F}";

    /// <summary>Lookup, customer and owner.</summary>
    public const string Lookup = "{270BD3DB-D9AF-4782-9025-509E298DEC0A}";

    /// <summary>Party list.</summary>
    public const string PartyList = "{CBFB742C-14E7-4A17-96BB-1A13F7F64AA2}";

    /// <summary>Regarding lookup of activities.</summary>
    public const string Regarding = "{F3015350-44A2-4AA0-97B5-00166532B5E9}";

    /// <summary>Subgrid.</summary>
    public const string Subgrid = "{E7A81278-8635-4D9E-8D4D-59480B391C5B}";

    /// <summary>Spacer.</summary>
    public const string Spacer = "{5546E6CD-394C-4BEE-94A8-4425E17EF6C6}";

    /// <summary>Web resource.</summary>
    public const string WebResource = "{9FDF5F91-88B1-47F4-AD53-C11EFC01A01D}";

    /// <summary>Iframe.</summary>
    public const string IFrame = "{FD2A7985-3187-444E-908D-6624B21F69C0}";

    /// <summary>Quick view form.</summary>
    public const string QuickView = "{5C5600E0-1D6E-4205-A272-BE80DA87FD42}";

    /// <summary>Timeline (notes).</summary>
    public const string Notes = "{06375649-C143-495E-A496-C962E5B4488E}";

    private static readonly Dictionary<string, string> UnboundKinds = new(StringComparer.OrdinalIgnoreCase)
    {
        [Spacer] = FormControlKinds.Spacer,
        [Subgrid] = FormControlKinds.Subgrid,
        ["{02D4264B-47E2-4B4C-AA95-F439F3F4D458}"] = FormControlKinds.Subgrid,
        [WebResource] = FormControlKinds.WebResource,
        [IFrame] = FormControlKinds.IFrame,
        [QuickView] = FormControlKinds.QuickView,
        [Notes] = FormControlKinds.Notes,
    };

    private static readonly Dictionary<string, string> ByType = new(StringComparer.OrdinalIgnoreCase)
    {
        ["String"] = Text,
        ["Memo"] = TextArea,
        ["Integer"] = WholeNumber,
        ["BigInt"] = WholeNumber,
        ["Decimal"] = DecimalNumber,
        ["Double"] = FloatingPoint,
        ["Money"] = Money,
        ["DateTime"] = DateTime,
        ["Boolean"] = TwoOptions,
        ["Picklist"] = Picklist,
        ["State"] = Picklist,
        ["Status"] = StatusReason,
        ["MultiSelectPicklist"] = MultiSelect,
        ["Lookup"] = Lookup,
        ["Customer"] = Lookup,
        ["Owner"] = Lookup,
        ["PartyList"] = PartyList,
    };

    private static readonly Dictionary<string, string> ByFormat = new(StringComparer.OrdinalIgnoreCase)
    {
        ["String/Email"] = Email,
        ["String/Url"] = Url,
        ["String/TickerSymbol"] = Ticker,
        ["String/TextArea"] = TextArea,
        ["Integer/Duration"] = Duration,
        ["Integer/TimeZone"] = TimeZone,
        ["Integer/Language"] = Language,
    };

    /// <summary>The kind of a control: bound controls are fields; unbound controls by class id.</summary>
    /// <param name="classId">The class id.</param>
    /// <param name="dataField">The bound column, if any.</param>
    /// <returns>The kind.</returns>
    public static string Kind(string classId, string? dataField)
    {
        // A quick view control is bound to its lookup column, so its class decides before the binding.
        if (UnboundKinds.TryGetValue(classId, out var kind))
        {
            return kind;
        }

        return string.IsNullOrEmpty(dataField) ? FormControlKinds.Other : FormControlKinds.Field;
    }

    /// <summary>The class id the form designer uses for a column, from its type and format.</summary>
    /// <param name="column">The column.</param>
    /// <returns>The class id, or null when the type cannot be placed on a form.</returns>
    public static string? For(FormColumn column)
    {
        ArgumentNullException.ThrowIfNull(column);
        if (column.Format is { } format && ByFormat.TryGetValue(column.Type + "/" + format, out var formatted))
        {
            return formatted;
        }

        // The activity regarding column has its own lookup control.
        return column.Type == "Lookup" && column.Name == "regardingobjectid" ? Regarding : ByType.GetValueOrDefault(column.Type);
    }
}
