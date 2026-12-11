// SPDX-License-Identifier: AGPL-3.0-only

namespace D365Tools.Connection.Profiles;

/// <summary>How a profile signs in.</summary>
public enum AuthenticationKind
{
    /// <summary>App registration with a client secret (the secret comes from a secret reference, never from the profile).</summary>
    ClientSecret,

    /// <summary>App registration with a certificate from a file or the certificate store.</summary>
    Certificate,

    /// <summary>App registration with a federated credential read from a workload identity token file.</summary>
    FederatedCredential,

    /// <summary>Managed identity of the hosting Azure resource.</summary>
    ManagedIdentity,

    /// <summary>Username and password (resource owner password credentials). Discouraged; fails for accounts with MFA.</summary>
    UsernamePassword,

    /// <summary>Interactive sign-in in the system browser with a loopback redirect.</summary>
    InteractiveBrowser,

    /// <summary>Device code sign-in for machines without a browser.</summary>
    DeviceCode,

    /// <summary>
    /// Windows (NTLM/Negotiate) sign-in to an on-premises server with a domain account (<c>DOMAIN\user</c>) and a
    /// password reference. The session uses the Web API instead of the SDK service client.
    /// </summary>
    Windows,
}
