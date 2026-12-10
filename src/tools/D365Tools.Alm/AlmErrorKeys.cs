// SPDX-License-Identifier: AGPL-3.0-only

using D365Tools.Runtime.I18n;

namespace D365Tools.Alm;

/// <summary>
/// Error keys of the ALM commands. The English texts live in <c>i18n/en.json</c>; a test keeps both in sync.
/// </summary>
public static class AlmErrorKeys
{
    /// <summary>The operation is not allowed for the environment type. Placeholders: <c>{name}</c>, <c>{type}</c>, <c>{operation}</c>.</summary>
    public static readonly TranslationKey EnvironmentNotAllowed = new("alm.guard.environmentNotAllowed");

    /// <summary>A build output is missing. Placeholder: <c>{path}</c>.</summary>
    public static readonly TranslationKey BuildOutputMissing = new("alm.build.outputMissing");

    /// <summary>A source file is newer than a build output. Placeholders: <c>{output}</c>, <c>{source}</c>.</summary>
    public static readonly TranslationKey BuildStale = new("alm.build.stale");

    /// <summary>The packager could not be started. Placeholder: <c>{command}</c>.</summary>
    public static readonly TranslationKey PackagerNotInstalled = new("alm.packager.notInstalled");

    /// <summary>The packager failed. Placeholders: <c>{command}</c>, <c>{exitCode}</c>.</summary>
    public static readonly TranslationKey PackagerFailed = new("alm.packager.failed");

    /// <summary>The solution manifest has no unique name. Placeholder: <c>{path}</c>.</summary>
    public static readonly TranslationKey UniqueNameMissing = new("alm.solution.uniqueNameMissing");

    /// <summary>An exported binary differs from the build output. Placeholder: <c>{files}</c>.</summary>
    public static readonly TranslationKey BinaryMismatch = new("alm.export.binaryMismatch");

    /// <summary>Another owner holds the deployment lock. Placeholders: <c>{owner}</c>, <c>{expiresOn}</c>.</summary>
    public static readonly TranslationKey LockHeld = new("alm.lock.held");

    /// <summary>The lock is not held by the caller. Placeholder: <c>{owner}</c>.</summary>
    public static readonly TranslationKey LockNotHeld = new("alm.lock.notHeld");

    /// <summary>The confirmation does not name the lock owner. Placeholder: <c>{owner}</c>.</summary>
    public static readonly TranslationKey LockConfirmationMismatch = new("alm.lock.confirmationMismatch");

    /// <summary>The lock changed while it was released. Placeholder: <c>{owner}</c>.</summary>
    public static readonly TranslationKey LockChanged = new("alm.lock.changed");

    /// <summary>The environment variable definition of the lock does not exist. Placeholder: <c>{name}</c>.</summary>
    public static readonly TranslationKey LockVariableMissing = new("alm.lock.variableMissing");

    /// <summary>The solution import failed. Placeholders: <c>{status}</c>, <c>{message}</c>.</summary>
    public static readonly TranslationKey ImportFailed = new("alm.deploy.importFailed");

    /// <summary>The solution import did not finish in time. Placeholder: <c>{minutes}</c>.</summary>
    public static readonly TranslationKey ImportTimeout = new("alm.deploy.importTimeout");

    /// <summary>A pipeline deployment got something other than a managed solution zip. Placeholder: <c>{path}</c>.</summary>
    public static readonly TranslationKey NotManaged = new("alm.deploy.notManaged");

    /// <summary>Web resources of the build do not exist in the environment. Placeholder: <c>{names}</c>.</summary>
    public static readonly TranslationKey WebResourceMissing = new("alm.push.webResourceMissing");

    /// <summary>The assembly file does not match the manifest. Placeholders: <c>{expected}</c>, <c>{actual}</c>.</summary>
    public static readonly TranslationKey AssemblyMismatch = new("alm.plugin.assemblyMismatch");

    /// <summary>A record with the same name but another id exists. Placeholders: <c>{name}</c>, <c>{id}</c>.</summary>
    public static readonly TranslationKey IdConflict = new("alm.plugin.idConflict");

    /// <summary>A step uses a setting the push cannot resolve yet. Placeholders: <c>{step}</c>, <c>{setting}</c>.</summary>
    public static readonly TranslationKey SettingUnsupported = new("alm.plugin.settingUnsupported");

    /// <summary>The environment does not know a message or message filter. Placeholders: <c>{message}</c>, <c>{table}</c>.</summary>
    public static readonly TranslationKey MessageUnknown = new("alm.plugin.messageUnknown");
}
