// SPDX-License-Identifier: AGPL-3.0-only

using System;
using D365Tools.Connection.Profiles;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.ConfigData;

/// <summary>A configuration data operation, for the environment guard.</summary>
public enum DataOperation
{
    /// <summary>Write the environment's data into the repository (read-only).</summary>
    Export,

    /// <summary>Compare the repository with the environment (read-only).</summary>
    Diff,

    /// <summary>Write the repository's data into the environment.</summary>
    Import,
}

/// <summary>
/// Keeps profile-based data commands on Dev: an import is refused for every other environment type (Test and
/// production get data from the pipeline), read-only operations only run elsewhere when explicitly allowed.
/// </summary>
public static class DataGuard
{
    /// <summary>Checks that the profile may be used for the operation.</summary>
    /// <param name="profile">The profile.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="allowNonDev">Allows a read-only operation against a non-Dev environment.</param>
    /// <exception cref="D365Exception">The operation is not allowed (<see cref="ConfigDataErrorKeys.EnvironmentNotAllowed"/>).</exception>
    public static void Require(ConnectionProfile profile, DataOperation operation, bool allowNonDev)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.EnvironmentType == EnvironmentType.Dev || (allowNonDev && IsReadOnly(operation)))
        {
            return;
        }

        throw new D365Exception(
            ConfigDataErrorKeys.EnvironmentNotAllowed,
            new TranslationArgument("name", profile.Name),
            new TranslationArgument("type", profile.EnvironmentType.ToString()),
            new TranslationArgument("operation", operation.ToString()));
    }

    /// <summary>Gets a value indicating whether an operation only reads.</summary>
    /// <param name="operation">The operation.</param>
    /// <returns>Whether it only reads.</returns>
    public static bool IsReadOnly(DataOperation operation) => operation is not DataOperation.Import;
}
