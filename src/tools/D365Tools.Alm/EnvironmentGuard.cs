// SPDX-License-Identifier: AGPL-3.0-only

using System;
using D365Tools.Connection.Profiles;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Alm;

/// <summary>An ALM operation, for the environment guard.</summary>
public enum AlmOperation
{
    /// <summary>Export a developer solution (read-only).</summary>
    Export,

    /// <summary>Compare the repository with the environment (read-only).</summary>
    Diff,

    /// <summary>Import a developer solution.</summary>
    Deploy,

    /// <summary>Upload web resources or plug-ins.</summary>
    Push,

    /// <summary>Read or release the deployment lock.</summary>
    Lock,
}

/// <summary>
/// Keeps ALM operations on Dev: writing operations are refused for every other environment type, read-only
/// operations only run elsewhere when explicitly allowed.
/// </summary>
public static class EnvironmentGuard
{
    /// <summary>Checks that the profile may be used for the operation.</summary>
    /// <param name="profile">The profile.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="allowNonDev">Allows a read-only operation against a non-Dev environment.</param>
    /// <exception cref="D365Exception">The operation is not allowed (<see cref="AlmErrorKeys.EnvironmentNotAllowed"/>).</exception>
    public static void Require(ConnectionProfile profile, AlmOperation operation, bool allowNonDev)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.EnvironmentType == EnvironmentType.Dev || (allowNonDev && IsReadOnly(operation)))
        {
            return;
        }

        throw new D365Exception(
            AlmErrorKeys.EnvironmentNotAllowed,
            new TranslationArgument("name", profile.Name),
            new TranslationArgument("type", profile.EnvironmentType.ToString()),
            new TranslationArgument("operation", operation.ToString()));
    }

    /// <summary>Gets a value indicating whether an operation only reads.</summary>
    /// <param name="operation">The operation.</param>
    /// <returns>Whether it only reads.</returns>
    public static bool IsReadOnly(AlmOperation operation) => operation is AlmOperation.Export or AlmOperation.Diff;
}
