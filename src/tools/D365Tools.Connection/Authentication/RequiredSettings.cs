// SPDX-License-Identifier: AGPL-3.0-only

using D365Tools.Connection.Msal;
using D365Tools.Connection.Profiles;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Connection.Authentication;

/// <summary>Reads required settings and reports missing ones with <see cref="ConnectionErrorKeys.SettingMissing"/>.</summary>
internal static class RequiredSettings
{
    /// <summary>The tenant used by user flows when the profile names none: any work or school account.</summary>
    public const string AnyOrganization = "organizations";

    /// <summary>Returns the value or throws when it is null or blank.</summary>
    /// <param name="value">The value.</param>
    /// <param name="kind">The authentication kind (for the message).</param>
    /// <param name="setting">The setting name (for the message).</param>
    /// <returns>The value.</returns>
    public static string Require(string? value, AuthenticationKind kind, string setting) =>
        string.IsNullOrWhiteSpace(value) ? throw Missing(kind, setting) : value;

    /// <summary>Creates the missing-setting error.</summary>
    /// <param name="kind">The authentication kind.</param>
    /// <param name="setting">The setting name.</param>
    /// <returns>The error.</returns>
    public static D365Exception Missing(AuthenticationKind kind, string setting) =>
        new(
            ConnectionErrorKeys.SettingMissing,
            new TranslationArgument("kind", kind),
            new TranslationArgument("setting", setting));

    /// <summary>The app registration of an app-only flow: tenant and client id are required.</summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The app registration.</returns>
    public static AppRegistration AppOnly(AuthenticationSettings settings) =>
        new(
            Require(settings.TenantId, settings.Kind, nameof(settings.TenantId)),
            Require(settings.ClientId, settings.Kind, nameof(settings.ClientId)));

    /// <summary>The app registration of a user flow: client id is required, tenant defaults to <see cref="AnyOrganization"/>.</summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The app registration.</returns>
    public static AppRegistration User(AuthenticationSettings settings) =>
        new(
            string.IsNullOrWhiteSpace(settings.TenantId) ? AnyOrganization : settings.TenantId,
            Require(settings.ClientId, settings.Kind, nameof(settings.ClientId)));
}
