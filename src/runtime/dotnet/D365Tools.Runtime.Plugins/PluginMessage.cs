// SPDX-License-Identifier: MIT

namespace D365Tools.Runtime.Plugins;

/// <summary>
/// Names of the platform messages plug-in steps are commonly registered for. A custom API uses its unique name,
/// which comes from its generated request class; pass it to the same methods.
/// </summary>
public static class PluginMessage
{
    /// <summary>Associates rows through a relationship.</summary>
    public const string Associate = "Associate";

    /// <summary>Assigns a row to a new owner.</summary>
    public const string Assign = "Assign";

    /// <summary>Creates a row.</summary>
    public const string Create = "Create";

    /// <summary>Deletes a row.</summary>
    public const string Delete = "Delete";

    /// <summary>Removes an association between rows.</summary>
    public const string Disassociate = "Disassociate";

    /// <summary>Grants access to a row.</summary>
    public const string GrantAccess = "GrantAccess";

    /// <summary>Merges two rows.</summary>
    public const string Merge = "Merge";

    /// <summary>Changes the access granted to a row.</summary>
    public const string ModifyAccess = "ModifyAccess";

    /// <summary>Retrieves a row.</summary>
    public const string Retrieve = "Retrieve";

    /// <summary>Retrieves several rows.</summary>
    public const string RetrieveMultiple = "RetrieveMultiple";

    /// <summary>Revokes access to a row.</summary>
    public const string RevokeAccess = "RevokeAccess";

    /// <summary>Sets the state of a row.</summary>
    public const string SetState = "SetState";

    /// <summary>Sets the state of a row (dynamic entity variant).</summary>
    public const string SetStateDynamicEntity = "SetStateDynamicEntity";

    /// <summary>Updates a row.</summary>
    public const string Update = "Update";

    /// <summary>Creates or updates a row.</summary>
    public const string Upsert = "Upsert";
}
