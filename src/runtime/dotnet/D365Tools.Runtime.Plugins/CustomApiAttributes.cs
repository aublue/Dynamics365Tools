// SPDX-License-Identifier: MIT

using System;

namespace D365Tools.Runtime.Plugins;

/// <summary>
/// Declares the custom API that a plug-in class implements. Parameters and response properties are declared with
/// <see cref="CustomApiRequestParameterAttribute"/> and <see cref="CustomApiResponsePropertyAttribute"/>. The
/// declaration feeds the registration manifest only; the runtime never reads it.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class CustomApiAttribute : Attribute
{
    /// <summary>Declares a custom API.</summary>
    /// <param name="uniqueName">The unique name with the publisher prefix, which is also the message name.</param>
    public CustomApiAttribute(string uniqueName)
    {
        UniqueName = uniqueName;
    }

    /// <summary>Gets the unique name.</summary>
    public string UniqueName { get; }

    /// <summary>Gets or sets the display name.</summary>
    public string? DisplayName { get; set; }

    /// <summary>Gets or sets the description.</summary>
    public string? Description { get; set; }

    /// <summary>Gets or sets what the API is bound to. Default: global.</summary>
    public CustomApiBindingType BindingType { get; set; } = CustomApiBindingType.Global;

    /// <summary>Gets or sets the logical name of the bound table, for table and table-collection bindings.</summary>
    public string? BoundTable { get; set; }

    /// <summary>Gets or sets a value indicating whether the API is a function (HTTP GET) instead of an action.</summary>
    public bool IsFunction { get; set; }

    /// <summary>Gets or sets a value indicating whether the API is hidden from metadata discovery.</summary>
    public bool IsPrivate { get; set; }

    /// <summary>Gets or sets which additional plug-in steps others may register on the API. Default: none.</summary>
    public CustomApiStepType AllowedStepType { get; set; } = CustomApiStepType.None;

    /// <summary>Gets or sets the privilege a caller needs; <see langword="null"/> for none.</summary>
    public string? ExecutePrivilegeName { get; set; }
}

/// <summary>Declares a request parameter of the custom API of a plug-in class. Declaration only; the runtime never reads it.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class CustomApiRequestParameterAttribute : Attribute
{
    /// <summary>Declares a request parameter.</summary>
    /// <param name="name">The unique name of the parameter.</param>
    /// <param name="type">The parameter type.</param>
    public CustomApiRequestParameterAttribute(string name, CustomApiParameterType type)
    {
        Name = name;
        Type = type;
    }

    /// <summary>Gets the unique name.</summary>
    public string Name { get; }

    /// <summary>Gets the type.</summary>
    public CustomApiParameterType Type { get; }

    /// <summary>Gets or sets a value indicating whether callers may omit the parameter.</summary>
    public bool IsOptional { get; set; }

    /// <summary>Gets or sets the logical name of the table, for row and row-reference parameters.</summary>
    public string? Table { get; set; }

    /// <summary>Gets or sets the display name.</summary>
    public string? DisplayName { get; set; }

    /// <summary>Gets or sets the description.</summary>
    public string? Description { get; set; }
}

/// <summary>Declares a response property of the custom API of a plug-in class. Declaration only; the runtime never reads it.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class CustomApiResponsePropertyAttribute : Attribute
{
    /// <summary>Declares a response property.</summary>
    /// <param name="name">The unique name of the property.</param>
    /// <param name="type">The property type.</param>
    public CustomApiResponsePropertyAttribute(string name, CustomApiParameterType type)
    {
        Name = name;
        Type = type;
    }

    /// <summary>Gets the unique name.</summary>
    public string Name { get; }

    /// <summary>Gets the type.</summary>
    public CustomApiParameterType Type { get; }

    /// <summary>Gets or sets the logical name of the table, for row and row-reference properties.</summary>
    public string? Table { get; set; }

    /// <summary>Gets or sets the display name.</summary>
    public string? DisplayName { get; set; }

    /// <summary>Gets or sets the description.</summary>
    public string? Description { get; set; }
}
