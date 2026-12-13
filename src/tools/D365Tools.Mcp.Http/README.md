# D365Tools.Mcp.Http

Hosted MCP server for Dataverse over Streamable HTTP (executable `d365tools-mcp-http`). It serves the same tools and
safeguards as the stdio server ([D365Tools.Mcp](../D365Tools.Mcp/README.md)) to callers authenticated by Entra ID,
and reads Dataverse with one app-only connection. License: AGPL-3.0-only. Target framework: `net11.0`.
Decisions: [ADR 0048](../../../docs/adr/0048-hosted-mcp-server-over-http.md).

> **Live behaviour unverified.** Tests run the host in process with locally signed tokens and a substituted
> Dataverse service. The server has not been run against a real Entra tenant, real MCP clients or Dataverse. (The
> stdio server is verified against on-premises 9.1; see [D365Tools.Mcp](../D365Tools.Mcp/README.md).)

## Endpoints

| Path                                            | Authentication              | Purpose                                                       |
| ----------------------------------------------- | --------------------------- | ------------------------------------------------------------- |
| `POST /mcp`                                     | Bearer token, role or scope | MCP over Streamable HTTP (stateless; no GET/DELETE sessions)  |
| `GET /healthz`                                  | none                        | Liveness and readiness: answers `ok`, never touches Dataverse |
| `GET /.well-known/oauth-protected-resource/mcp` | none                        | Protected resource metadata (RFC 9728) for MCP clients        |

Everything else needs an authenticated caller. Requests with an `Origin` header are refused (no CORS).

## Settings

Environment variables. Nothing here is a secret; the server refuses to start when a required value is missing.

| Variable                         | Default                              | Meaning                                                                          |
| -------------------------------- | ------------------------------------ | -------------------------------------------------------------------------------- |
| `DVT_MCP_HTTP_TENANT_ID`         | required                             | Entra tenant whose v2 access tokens are accepted                                 |
| `DVT_MCP_HTTP_AUDIENCE`          | required                             | Accepted audiences, comma-separated (application id URI and/or client id)        |
| `DVT_MCP_HTTP_REQUIRED_ROLE`     | -                                    | App role an app-only caller must hold                                            |
| `DVT_MCP_HTTP_REQUIRED_SCOPE`    | -                                    | Delegated scope a user caller must hold; at least one of role or scope is needed |
| `DVT_MCP_HTTP_WRITE_ROLE`        | -                                    | App role that unlocks write tools for a caller; required with write access       |
| `DVT_MCP_HTTP_AUTHORITY_HOST`    | `https://login.microsoftonline.com/` | Authority host for inbound tokens                                                |
| `DVT_MCP_HTTP_RESOURCE`          | inferred                             | Public URL of the MCP endpoint in the resource metadata                          |
| `DVT_MCP_HTTP_RATE_LIMIT`        | `120`                                | MCP requests per caller and minute (1-10000)                                     |
| `DVT_MCP_HTTP_MAX_REQUEST_BYTES` | `1048576`                            | Largest request body (1 KiB - 16 MiB)                                            |
| `DVT_MCP_HTTP_PORT`              | `8080`                               | Listening port                                                                   |
| `DVT_MCP_HTTP_DATAVERSE_URL`     | required                             | Dataverse environment URL (https)                                                |
| `DVT_MCP_HTTP_ENVIRONMENT_TYPE`  | required                             | `Dev`, `Build`, `Test` or `Prod` (drives the production write guard)             |
| `DVT_MCP_HTTP_AUTH`              | `ManagedIdentity`                    | Outbound sign-in: `ManagedIdentity`, `ClientSecret` or `FederatedCredential`     |
| `DVT_MCP_HTTP_CLIENT_ID`         | `AZURE_CLIENT_ID`                    | App registration, or the user-assigned managed identity                          |
| `DVT_MCP_HTTP_SECRET_REFERENCE`  | -                                    | `env:NAME` of the client secret (a Container Apps secret from Key Vault)         |

All `DVT_MCP_*` settings and command-line options of the stdio server (toolsets, access policy, row limit, response
budget, metadata snapshot, write switches) apply as well. `DVT_MCP_PROFILE` only names the connection in audit lines
(default `hosted`); the hosted server reads no profile file and never caches metadata on disk.

## Authentication and identity

- Register an application for the server in Entra ID with `requestedAccessTokenVersion = 2`, an application id URI,
  an app role for app-only callers (for example `Mcp.Read`) and/or a delegated scope for user callers.
- Tokens are validated against the tenant authority, the audiences and their lifetime. The caller's object id
  (`oid`) is written to every audit line as `caller`; tokens and names are never logged.
- Dataverse is read as the application user of the managed identity (or app registration). Callers are **not**
  impersonated, so give that application user a narrow security role and use the access policy. On-behalf-of is
  future work.

## Writes

Off by default. They need `DVT_MCP_ALLOW_WRITE=true` and `DVT_MCP_HTTP_WRITE_ROLE`, and are offered only to callers
with that role; production environments also need `DVT_MCP_ALLOW_PRODUCTION_WRITE=true`. Hosted clients cannot be
asked through elicitation, so every write uses the preview and confirmation token flow. Tokens are bound to the
caller and to the replica that issued them.

## Run locally

```sh
dotnet run --project src/tools/D365Tools.Mcp.Http
```

With the settings above in the environment. A local run signs in to Dataverse with the configured app-only method;
managed identity only works inside Azure.

## Dependencies

| Package                                         | License    |
| ----------------------------------------------- | ---------- |
| `ModelContextProtocol.AspNetCore`               | Apache-2.0 |
| `Microsoft.AspNetCore.Authentication.JwtBearer` | MIT        |
