// SPDX-License-Identifier: MIT

using System.Diagnostics.CodeAnalysis;

namespace D365Tools.Runtime.Plugins;

/// <summary>The user a plug-in step runs as.</summary>
public enum PluginRunAs
{
    /// <summary>The user who called the message.</summary>
    CallingUser = 0,

    /// <summary>The system user of the environment.</summary>
    System = 1,

    /// <summary>A specific user, named by a key that is resolved per environment.</summary>
    User = 2,
}

/// <summary>Which entity image a step receives. The values are the platform's image type numbers.</summary>
public enum PluginImageType
{
    /// <summary>The row before the main operation.</summary>
    Pre = 0,

    /// <summary>The row after the main operation; post-operation steps only.</summary>
    Post = 1,

    /// <summary>Both images under the same name.</summary>
    Both = 2,
}

/// <summary>What a custom API is bound to. The values are the platform's binding type numbers.</summary>
public enum CustomApiBindingType
{
    /// <summary>Not bound to a table.</summary>
    Global = 0,

    /// <summary>Bound to one row of a table.</summary>
    Entity = 1,

    /// <summary>Bound to a collection of rows of a table.</summary>
    EntityCollection = 2,
}

/// <summary>Which plug-in steps others may register on a custom API. The values are the platform's numbers.</summary>
public enum CustomApiStepType
{
    /// <summary>No additional steps.</summary>
    None = 0,

    /// <summary>Asynchronous steps only.</summary>
    AsyncOnly = 1,

    /// <summary>Synchronous and asynchronous steps.</summary>
    SyncAndAsync = 2,
}

/// <summary>The type of a custom API request parameter or response property. The values are the platform's numbers.</summary>
[SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "The member names are the platform's parameter type names, which developers look up in the documentation.")]
public enum CustomApiParameterType
{
    /// <summary>A Boolean.</summary>
    Boolean = 0,

    /// <summary>A date and time.</summary>
    DateTime = 1,

    /// <summary>A decimal number.</summary>
    Decimal = 2,

    /// <summary>A row.</summary>
    Entity = 3,

    /// <summary>A collection of rows.</summary>
    EntityCollection = 4,

    /// <summary>A reference to a row.</summary>
    EntityReference = 5,

    /// <summary>A floating-point number.</summary>
    Float = 6,

    /// <summary>A whole number.</summary>
    Integer = 7,

    /// <summary>A currency amount.</summary>
    Money = 8,

    /// <summary>A choice value.</summary>
    Picklist = 9,

    /// <summary>A string.</summary>
    String = 10,

    /// <summary>An array of strings.</summary>
    StringArray = 11,

    /// <summary>A unique identifier.</summary>
    Guid = 12,
}
