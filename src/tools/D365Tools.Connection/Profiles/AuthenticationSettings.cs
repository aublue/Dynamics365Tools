// SPDX-License-Identifier: AGPL-3.0-only

namespace D365Tools.Connection.Profiles;

/// <summary>
/// The non-secret parameters of a sign-in. There is deliberately no property for a secret, password or token:
/// secrets are referenced through <see cref="SecretReference"/> (for example <c>env:DVT_CLIENT_SECRET</c>) and
/// resolved only when a token is needed.
/// </summary>
public sealed record AuthenticationSettings
{
    /// <summary>Gets the authentication kind.</summary>
    public required AuthenticationKind Kind { get; init; }

    /// <summary>Gets the Entra tenant id or domain. User flows default to <c>organizations</c>.</summary>
    public string? TenantId { get; init; }

    /// <summary>Gets the application (client) id; for a managed identity, the optional user-assigned client id.</summary>
    public string? ClientId { get; init; }

    /// <summary>Gets the thumbprint of a certificate in the current user's store.</summary>
    public string? CertificateThumbprint { get; init; }

    /// <summary>Gets the path of a PKCS#12 certificate file.</summary>
    public string? CertificatePath { get; init; }

    /// <summary>Gets the username (login hint for user flows, account for username/password).</summary>
    public string? Username { get; init; }

    /// <summary>
    /// Gets the reference to the secret (client secret, password, or certificate file password),
    /// in the form <c>env:NAME</c> or <c>keyring:NAME</c>.
    /// </summary>
    public string? SecretReference { get; init; }

    /// <summary>Gets the path of the workload identity token file for federated credentials.</summary>
    public string? TokenFilePath { get; init; }
}
