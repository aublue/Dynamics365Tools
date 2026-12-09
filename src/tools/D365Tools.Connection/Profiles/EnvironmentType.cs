// SPDX-License-Identifier: AGPL-3.0-only

namespace D365Tools.Connection.Profiles;

/// <summary>The role of a Dataverse environment. Production environments are guarded against accidental writes.</summary>
public enum EnvironmentType
{
    /// <summary>A (shared) development environment.</summary>
    Dev,

    /// <summary>A build or validation environment used by pipelines.</summary>
    Build,

    /// <summary>A test environment.</summary>
    Test,

    /// <summary>A production environment.</summary>
    Prod,
}
