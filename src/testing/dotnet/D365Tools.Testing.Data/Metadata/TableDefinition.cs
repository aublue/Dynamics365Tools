// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Testing.Data.Metadata;

/// <summary>
/// What the in-memory service knows about one table. A registered table only accepts its declared columns, with
/// values of the declared .NET type (the type the SDK uses, for example <see cref="EntityReference"/> for lookups,
/// <see cref="OptionSetValue"/> for choices, <see cref="Money"/> for currency).
/// </summary>
public sealed class TableDefinition
{
    private readonly Dictionary<string, Type> _attributes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<string>> _alternateKeys = new(StringComparer.Ordinal);

    /// <summary>Creates a table with its primary key column (type <see cref="Guid"/>).</summary>
    public TableDefinition(string logicalName, string primaryIdAttribute)
    {
        LogicalName = logicalName;
        PrimaryIdAttribute = primaryIdAttribute;
        _attributes[primaryIdAttribute] = typeof(Guid);
    }

    /// <summary>The logical name of the table.</summary>
    public string LogicalName { get; }

    /// <summary>The logical name of the primary key column.</summary>
    public string PrimaryIdAttribute { get; }

    /// <summary>The columns and the .NET type of their values.</summary>
    public IReadOnlyDictionary<string, Type> Attributes => _attributes;

    /// <summary>The alternate keys and their columns.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> AlternateKeys => _alternateKeys;

    /// <summary>
    /// Reads a generated early-bound class: the logical name, the <c>PrimaryIdAttribute</c> constant (or
    /// <c>&lt;table&gt;id</c>) and every property marked with <see cref="AttributeLogicalNameAttribute"/>.
    /// Alternate keys are not part of the class; add them with <see cref="WithAlternateKey"/>.
    /// </summary>
    public static TableDefinition FromEarlyBound<TEntity>()
        where TEntity : Entity, new()
    {
        var type = typeof(TEntity);
        var logicalName = new TEntity().LogicalName;
        var primaryId = type.GetField("PrimaryIdAttribute", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as string;
        var table = new TableDefinition(logicalName, primaryId ?? logicalName + "id");
        foreach (var property in type.GetProperties())
        {
            var column = property.GetCustomAttribute<AttributeLogicalNameAttribute>();
            if (column is not null)
            {
                table.WithAttribute(column.LogicalName, Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType);
            }
        }

        return table;
    }

    /// <summary>Declares a column and the .NET type of its values.</summary>
    public TableDefinition WithAttribute(string logicalName, Type valueType)
    {
        _attributes[logicalName] = valueType;
        return this;
    }

    /// <summary>Declares an alternate key; rows must have unique values for its columns.</summary>
    public TableDefinition WithAlternateKey(string keyName, params string[] attributes)
    {
        _alternateKeys[keyName] = attributes.ToList();
        return this;
    }

    internal void RequireAttribute(string attribute)
    {
        if (!_attributes.ContainsKey(attribute))
        {
            throw Faults.UnknownAttribute(LogicalName, attribute);
        }
    }

    internal void Validate(string attribute, object? value)
    {
        RequireAttribute(attribute);
        var expected = _attributes[attribute];
        if (value is not null && !expected.IsInstanceOfType(value))
        {
            throw Faults.WrongType(LogicalName, attribute, expected, value.GetType());
        }
    }
}
