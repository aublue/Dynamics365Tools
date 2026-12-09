// SPDX-License-Identifier: AGPL-3.0-only

using System;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;

namespace D365Tools.Connection.Profiles;

/// <summary>Checks the values of a profile before it is stored.</summary>
internal static class ProfileValidator
{
    /// <summary>Throws when the name is blank or the environment URL is not an absolute HTTPS URL.</summary>
    /// <param name="profile">The profile.</param>
    /// <exception cref="D365Exception">A value is invalid (<see cref="ConnectionErrorKeys.ProfileInvalid"/>).</exception>
    public static void Validate(ConnectionProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (string.IsNullOrWhiteSpace(profile.Name))
        {
            throw Invalid(profile, nameof(ConnectionProfile.Name));
        }

        if (!IsHttps(profile.EnvironmentUrl))
        {
            throw Invalid(profile, nameof(ConnectionProfile.EnvironmentUrl));
        }
    }

    private static bool IsHttps(Uri url) =>
        url.IsAbsoluteUri && string.Equals(url.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal);

    private static D365Exception Invalid(ConnectionProfile profile, string setting) =>
        new(
            ConnectionErrorKeys.ProfileInvalid,
            new TranslationArgument("name", profile.Name),
            new TranslationArgument("setting", setting));
}
