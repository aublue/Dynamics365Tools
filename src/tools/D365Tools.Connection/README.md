# D365Tools.Connection

Connection profiles, sign-in providers and the Dataverse connection factory for the D365Tools tools
(CLI, MCP server, generators). License: AGPL-3.0-only. Target framework: `net11.0`.

Tools never sign in themselves. They receive a ready `DataverseConnection` (an
`IOrganizationServiceAsync2` plus `ConnectionCapabilities`) from `IDataverseConnectionFactory`; how the
token was obtained is invisible to them.

> **Live verification.** The `windows` kind and its Web API client (direct managed NTLM) are verified against
> Dynamics 365 CE 9.1 on-premises by the smoke tests in `tests/integration/D365Tools.OnPremises.Smoke`
> (`npm run test:live`): WhoAmI, RetrieveVersion, metadata (RetrieveEntity, RetrieveMetadataChanges,
> RetrieveOptionSet), CRUD with typed values and row versions, lookups, paging, long queries in `$batch`,
> ExecuteMultiple, ExecuteTransaction, associate and disassociate, SetState, solution export, import and publish.
> The OAuth kinds are unit-tested offline only (NSubstitute fakes, an in-process fake of the identity platform):
> sign-in against a real Entra tenant, the libsecret keyring on a desktop session, managed identity on Azure and the
> connection to Dataverse online have **not** been verified yet.

## Building blocks

| Type                                                         | Purpose                                                                                                                                         |
| ------------------------------------------------------------ | ----------------------------------------------------------------------------------------------------------------------------------------------- |
| `ConnectionProfile`, `AuthenticationSettings`                | Name, environment URL, environment type (`dev`, `build`, `test`, `prod`), authentication kind and its non-secret parameters.                    |
| `IConnectionProfileStore` / `JsonFileConnectionProfileStore` | Profiles in one JSON file, by default `$XDG_CONFIG_HOME/d365tools/profiles.json` (`ConfigurationPaths`; the path is injectable).                |
| `ITokenProvider`                                             | Scopes in, `AccessToken` out. `AccessToken.ToString()` never shows the token.                                                                   |
| `IAuthenticationProvider` / `ITokenProviderFactory`          | One provider per authentication kind; `TokenProviderFactory` picks it by kind. `AuthenticationProviders.CreateAll` registers the built-in ones. |
| `IIdentityClientFactory` / `MsalIdentityClientFactory`       | The narrow seam to MSAL.NET; providers only map settings onto it.                                                                               |
| `ITokenCachePersistence` / `KeyringTokenCachePersistence`    | Persists the user token cache in the Linux keyring (libsecret).                                                                                 |
| `ISecretResolver`                                            | Resolves secret references: `env:NAME` (environment variable) or `keyring:NAME` (libsecret via `secret-tool`).                                  |
| `IDataverseConnectionFactory` / `DataverseConnectionFactory` | Guard + token provider + `ServiceClient` with a token callback (no connection strings).                                                         |
| `IServiceConnector` / `WindowsServiceConnector`              | Connects kinds without tokens; `windows` returns `OrganizationWebApiClient` (Web API over NTLM, ADR 0053).                                      |
| `SecretRedactor`, `RedactingLogger`                          | Remove tokens and secrets from log text; the Dataverse client and MSAL log only through them.                                                   |

## Profiles

```json
{
  "profiles": [
    {
      "name": "dev",
      "environmentUrl": "https://contoso-dev.crm4.dynamics.com/",
      "environmentType": "dev",
      "authentication": { "kind": "interactiveBrowser", "clientId": "<public client app id>" }
    },
    {
      "name": "ci",
      "environmentUrl": "https://contoso-build.crm4.dynamics.com/",
      "environmentType": "build",
      "authentication": {
        "kind": "clientSecret",
        "tenantId": "<tenant id>",
        "clientId": "<app id>",
        "secretReference": "env:DVT_CLIENT_SECRET"
      }
    }
  ]
}
```

The file never contains secrets. Unknown properties are rejected, so a hand-added `"clientSecret"` makes the
file invalid (`connection.profile.fileInvalid`) instead of being kept. The file is written atomically with
owner-only permissions.

## Authentication kinds

| Kind                  | Required settings                                                       | Notes                                                                                                                                                                  |
| --------------------- | ----------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `clientSecret`        | `tenantId`, `clientId`, `secretReference`                               | Secret from `env:` or `keyring:`, never from the profile.                                                                                                              |
| `certificate`         | `tenantId`, `clientId`, `certificatePath` or `certificateThumbprint`    | PKCS#12 file (password via `secretReference`) or the current user's `My` store.                                                                                        |
| `federatedCredential` | `tenantId`, `clientId`, `tokenFilePath` or `AZURE_FEDERATED_TOKEN_FILE` | Workload identity federation; the token file (for example a GitHub Actions OIDC token written by a workflow step) is re-read for every token request.                  |
| `managedIdentity`     | optional `clientId` (user-assigned)                                     | Hosted scenarios only.                                                                                                                                                 |
| `usernamePassword`    | `clientId`, `username`, `secretReference`                               | **Discouraged** (ROPC): fails for accounts with MFA, federation or conditional access; MSAL marks the API obsolete. Logs a warning on every use.                       |
| `interactiveBrowser`  | `clientId`                                                              | System browser with loopback redirect `http://localhost` (register it on the public client app). `tenantId` defaults to `organizations`; `username` is the login hint. |
| `deviceCode`          | `clientId`                                                              | For SSH sessions and containers; the code is shown through `IDeviceCodePresenter`.                                                                                     |
| `windows`             | `username` (`DOMAIN\user`), `secretReference`                           | On-premises 9.1 with NTLM from Linux (managed .NET NTLM). Uses the Web API client instead of `ServiceClient`; `http` is allowed. See ADR 0053.                         |

User flows (the last three) first try the cached token (silent refresh) and sign in only when needed;
concurrent requests share one sign-in.

## Token cache

User tokens are cached with `Microsoft.Identity.Client.Extensions.Msal`, encrypted in the Linux keyring
(libsecret, schema `dev.d365tools.tokencache`). The lock file lives in `$XDG_CACHE_HOME/d365tools`. Without a
keyring the sign-in fails with `connection.tokenCache.keyringUnavailable`. An unencrypted cache file is used
only when `TokenCacheOptions.AllowUnencryptedFallback` is set explicitly, and then a warning is logged. The CLI and
the stdio MCP server set it only when `DVT_TOKEN_CACHE_UNENCRYPTED` is `1` or `true`
(`TokenCacheOptions.FromEnvironment`), meant for keyring-less environments such as dev containers. Prefer
non-interactive kinds with `env:NAME` secret references there (docs/adr/0057).

## Environment guard

`ConnectionRequest` is read-only by default. A write-capable session for a profile with
`environmentType: prod` requires `AllowProductionWrite`; otherwise `connection.guard.productionWriteNotAllowed`
is thrown before any sign-in. Tools check `ConnectionCapabilities.CanWrite` before writing.

## Errors and logging

All errors are `D365Exception`s with keys from `ConnectionErrorKeys` (English texts in `i18n/en.json`).
Identity platform errors become `connection.authentication.failed` with the MSAL error code as `{reason}`;
details stay in the inner exception, for logs only. MSAL diagnostics (warning and above, no PII) and Dataverse
client logs pass through `SecretRedactor`.

## Composition example

```csharp
var environment = new ProcessEnvironmentVariables();
var paths = new ConfigurationPaths(environment);
var secrets = new SecretResolver([new EnvironmentSecretSource(environment), new KeyringSecretSource(new ProcessRunner())]);
var cache = new KeyringTokenCachePersistence(
    new TokenCacheOptions { CacheDirectory = paths.CacheDirectory() }, new MsalCacheStorageFactory(), logger);
var clients = new MsalIdentityClientFactory(new MsalOptions(), cache, logger);
var tokens = new TokenProviderFactory(AuthenticationProviders.CreateAll(
    clients, secrets, new CertificateLoader(secrets), environment, deviceCodePresenter, logger));
var connections = new DataverseConnectionFactory(tokens, new ServiceClientBuilder(logger));

var profile = await new JsonFileConnectionProfileStore(paths.ProfileFile()).GetAsync("dev", cancellationToken);
using var connection = await connections.ConnectAsync(profile, ConnectionRequest.ReadOnly, cancellationToken);
```

## Dependencies

| Package                                     | License                                                      |
| ------------------------------------------- | ------------------------------------------------------------ |
| `Microsoft.PowerPlatform.Dataverse.Client`  | Microsoft .NET library license (`LicenseRef-MS-NET-Library`) |
| `Microsoft.Identity.Client` (MSAL.NET)      | MIT                                                          |
| `Microsoft.Identity.Client.Extensions.Msal` | MIT                                                          |

`Azure.Identity` is not used: MSAL.NET covers all seven flows, including managed identity, with one cache model.
