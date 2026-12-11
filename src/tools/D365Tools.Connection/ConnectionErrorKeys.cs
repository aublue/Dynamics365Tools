// SPDX-License-Identifier: AGPL-3.0-only

using D365Tools.Runtime.I18n;

namespace D365Tools.Connection;

/// <summary>
/// Error keys of the connection component. The English texts live in <c>i18n/en.json</c>; a test keeps both in sync.
/// </summary>
public static class ConnectionErrorKeys
{
    /// <summary>No profile with the given name exists. Placeholder: <c>{name}</c>.</summary>
    public static readonly TranslationKey ProfileNotFound = new("connection.profile.notFound");

    /// <summary>The profile file cannot be read or parsed. Placeholder: <c>{path}</c>.</summary>
    public static readonly TranslationKey ProfileFileInvalid = new("connection.profile.fileInvalid");

    /// <summary>A profile value is invalid. Placeholders: <c>{name}</c>, <c>{setting}</c>.</summary>
    public static readonly TranslationKey ProfileInvalid = new("connection.profile.invalid");

    /// <summary>A setting required by the authentication kind is missing. Placeholders: <c>{kind}</c>, <c>{setting}</c>.</summary>
    public static readonly TranslationKey SettingMissing = new("connection.profile.settingMissing");

    /// <summary>Neither the XDG directory nor the home directory is known. Placeholder: <c>{variable}</c>.</summary>
    public static readonly TranslationKey HomeDirectoryUnknown = new("connection.configuration.homeDirectoryUnknown");

    /// <summary>No provider is registered for the authentication kind. Placeholder: <c>{kind}</c>.</summary>
    public static readonly TranslationKey AuthenticationKindUnsupported = new("connection.authentication.kindUnsupported");

    /// <summary>The identity platform refused or failed the sign-in. Placeholder: <c>{reason}</c>.</summary>
    public static readonly TranslationKey AuthenticationFailed = new("connection.authentication.failed");

    /// <summary>A secret reference could not be resolved. Placeholder: <c>{reference}</c>.</summary>
    public static readonly TranslationKey SecretNotFound = new("connection.secret.notFound");

    /// <summary>A secret reference uses an unknown source. Placeholder: <c>{reference}</c>.</summary>
    public static readonly TranslationKey SecretSourceUnsupported = new("connection.secret.sourceUnsupported");

    /// <summary>No certificate with the thumbprint is in the store. Placeholder: <c>{thumbprint}</c>.</summary>
    public static readonly TranslationKey CertificateNotFound = new("connection.certificate.notFound");

    /// <summary>The certificate file cannot be read. Placeholder: <c>{path}</c>.</summary>
    public static readonly TranslationKey CertificateUnreadable = new("connection.certificate.unreadable");

    /// <summary>The certificate has no private key. Placeholder: <c>{thumbprint}</c>.</summary>
    public static readonly TranslationKey CertificateWithoutPrivateKey = new("connection.certificate.noPrivateKey");

    /// <summary>The federated token file cannot be read. Placeholder: <c>{path}</c>.</summary>
    public static readonly TranslationKey FederatedTokenUnreadable = new("connection.federatedToken.unreadable");

    /// <summary>The token cache cannot be stored in the system keyring.</summary>
    public static readonly TranslationKey KeyringUnavailable = new("connection.tokenCache.keyringUnavailable");

    /// <summary>A write-capable session for a production profile was requested without the allow flag. Placeholder: <c>{name}</c>.</summary>
    public static readonly TranslationKey ProductionWriteNotAllowed = new("connection.guard.productionWriteNotAllowed");

    /// <summary>The Dataverse client could not connect. Placeholder: <c>{host}</c>.</summary>
    public static readonly TranslationKey DataverseConnectFailed = new("connection.dataverse.connectFailed");

    /// <summary>The on-premises server refused the Windows credentials (HTTP 401). Placeholder: <c>{host}</c>.</summary>
    public static readonly TranslationKey WindowsAuthenticationFailed = new("connection.windows.authenticationFailed");

    /// <summary>The Web API client does not implement an organization request. Placeholder: <c>{request}</c>.</summary>
    public static readonly TranslationKey WebApiRequestUnsupported = new("connection.webApi.requestUnsupported");

    /// <summary>A query cannot be translated to FetchXML. Placeholder: <c>{feature}</c>.</summary>
    public static readonly TranslationKey WebApiQueryUnsupported = new("connection.webApi.queryUnsupported");

    /// <summary>A column value cannot be sent through the Web API. Placeholders: <c>{column}</c>, <c>{type}</c>.</summary>
    public static readonly TranslationKey WebApiValueUnsupported = new("connection.webApi.valueUnsupported");

    /// <summary>The Web API answered with an error that carries no Dataverse fault. Placeholder: <c>{status}</c>.</summary>
    public static readonly TranslationKey WebApiRequestFailed = new("connection.webApi.requestFailed");

    /// <summary>The Web API knows no table with the logical name. Placeholder: <c>{table}</c>.</summary>
    public static readonly TranslationKey WebApiTableUnknown = new("connection.webApi.tableUnknown");
}
