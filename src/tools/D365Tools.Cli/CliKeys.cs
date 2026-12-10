// SPDX-License-Identifier: AGPL-3.0-only

using D365Tools.Runtime.I18n;

namespace D365Tools.Cli;

/// <summary>Keys of the CLI texts. The English texts live in <c>i18n/en.json</c>; a test keeps both in sync.</summary>
internal static class CliKeys
{
    public static readonly TranslationKey Cancelled = new("cli.cancelled");

    public static readonly TranslationKey DeviceCodePrompt = new("cli.deviceCode.prompt");

    public static readonly TranslationKey SignedIn = new("cli.login.signedIn");

    public static readonly TranslationKey NewCreated = new("cli.new.created");

    public static readonly TranslationKey NewEdited = new("cli.new.edited");

    public static readonly TranslationKey NewWouldCreate = new("cli.new.wouldCreate");

    public static readonly TranslationKey NewWouldEdit = new("cli.new.wouldEdit");

    public static readonly TranslationKey ManifestOutdated = new("cli.plugin.manifest.outdated");

    public static readonly TranslationKey ManifestUpToDate = new("cli.plugin.manifest.upToDate");

    public static readonly TranslationKey ProfileExists = new("cli.profile.exists");

    public static readonly TranslationKey Unexpected = new("cli.unexpected");

    public static readonly TranslationKey UsageCheckNeedsOut = new("cli.usage.checkNeedsOut");

    public static readonly TranslationKey UsageInvalid = new("cli.usage.invalid");

    public static readonly TranslationKey UsageSecretReference = new("cli.usage.secretReference");

    public static readonly TranslationKey Connected = new("cli.whoami.connected");
}
