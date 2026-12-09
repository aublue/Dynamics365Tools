// SPDX-License-Identifier: AGPL-3.0-only

using D365Tools.Connection.Profiles;

namespace D365Tools.Cli;

/// <summary>The JSON form of a profile; secrets never appear, only the reference.</summary>
/// <param name="Name">The profile name.</param>
/// <param name="EnvironmentUrl">The environment URL.</param>
/// <param name="EnvironmentType">The environment type, camelCase.</param>
/// <param name="Authentication">The authentication settings.</param>
internal sealed record ProfileView(string Name, string EnvironmentUrl, string EnvironmentType, AuthenticationView Authentication)
{
    /// <summary>Creates the view of a profile.</summary>
    /// <param name="profile">The profile.</param>
    /// <returns>The view.</returns>
    public static ProfileView From(ConnectionProfile profile) =>
        new(
            profile.Name,
            profile.EnvironmentUrl.AbsoluteUri,
            CliJson.Name(profile.EnvironmentType),
            new AuthenticationView(
                CliJson.Name(profile.Authentication.Kind),
                profile.Authentication.TenantId,
                profile.Authentication.ClientId,
                profile.Authentication.CertificateThumbprint,
                profile.Authentication.CertificatePath,
                profile.Authentication.Username,
                profile.Authentication.SecretReference,
                profile.Authentication.TokenFilePath));
}

/// <summary>The JSON form of the authentication settings of a profile.</summary>
/// <param name="Kind">The authentication kind, camelCase.</param>
/// <param name="TenantId">The tenant.</param>
/// <param name="ClientId">The application.</param>
/// <param name="CertificateThumbprint">The certificate thumbprint.</param>
/// <param name="CertificatePath">The certificate file.</param>
/// <param name="Username">The user name.</param>
/// <param name="SecretReference">The secret reference (<c>env:</c> or <c>keyring:</c>), never the secret.</param>
/// <param name="TokenFilePath">The federated token file.</param>
internal sealed record AuthenticationView(
    string Kind,
    string? TenantId,
    string? ClientId,
    string? CertificateThumbprint,
    string? CertificatePath,
    string? Username,
    string? SecretReference,
    string? TokenFilePath);

/// <summary>Result of <c>auth profile list</c>.</summary>
/// <param name="Profiles">The profiles.</param>
internal sealed record ProfileListDocument(ProfileView[] Profiles);

/// <summary>Result of <c>auth profile show</c> and <c>auth profile add</c>.</summary>
/// <param name="Profile">The profile.</param>
internal sealed record ProfileDocument(ProfileView Profile);

/// <summary>Result of <c>auth profile remove</c>.</summary>
/// <param name="Removed">The name of the removed profile.</param>
internal sealed record ProfileRemovedDocument(string Removed);
