# 48. Hosted MCP server over Streamable HTTP with Entra ID and app-only access

- Status: Accepted
- Date: 2026-12-10

## Context

The MCP server ([ADR 0020](0020-mcp-server.md), [ADR 0035](0035-mcp-defaults-and-metadata.md),
[ADR 0044](0044-mcp-write-tools-and-confirmation.md)) only ran over stdio. [ADR 0047](0047-container-image-and-infrastructure.md)
prepared a container image and an Azure Container Apps skeleton without ingress. A hosted variant must authenticate
every caller, must not need secrets in configuration, must keep the safeguards of the stdio server, and must be
testable without Azure, Entra ID or Dataverse.

## Decision

**Host**

- A new executable project `D365Tools.Mcp.Http` (`d365tools-mcp-http`) instead of a mode of the stdio host. The stdio
  host stays free of ASP.NET Core, and the container only ships the HTTP host.
- ASP.NET Core minimal hosting with the Streamable HTTP transport of the official SDK (`ModelContextProtocol.AspNetCore`
  2.4.1, Apache-2.0, same version as `ModelContextProtocol.Core`). Endpoint `/mcp`, **stateless** mode: no session
  affinity is needed behind Container Apps, and every request gets fresh server options for its caller.
- `/healthz` answers `ok` anonymously, without touching Dataverse and without rate limiting. Container Apps uses it
  for liveness, readiness and startup probes (the distroless image has no shell for an image health check).
- The listening port comes from `DVT_MCP_HTTP_PORT` (default 8080); Kestrel sends no `Server` header.

**Inbound authentication**

- Entra ID access tokens (JWT bearer, `Microsoft.AspNetCore.Authentication.JwtBearer`, MIT): issuer
  `<authority host>/<tenant>/v2.0` (v2 tokens only), configured audiences, lifetime with two minutes of clock skew,
  signing keys from the tenant's OpenID metadata. Inbound claim mapping is off, so the raw `oid`, `roles` and `scp`
  claims are used.
- Every endpoint except the health check and the protected resource metadata requires an authenticated caller with
  an object id and either the configured app role (app-only callers) or the configured delegated scope (user callers).
  The server refuses to start when neither is configured. Missing or invalid tokens get `401` with a
  `WWW-Authenticate` challenge that points to the protected resource metadata; authenticated callers without the
  permission get `403`.
- The MCP authorization spec's protected resource metadata (RFC 9728) is served by the SDK's MCP authentication
  handler at `/.well-known/oauth-protected-resource/mcp`: authorization server (the tenant authority), the scope
  `<first audience>/<scope>`, bearer in the header only. The resource URI is fixed with `DVT_MCP_HTTP_RESOURCE` or
  inferred from the request.
- The caller's object id is the only identity the server keeps: it partitions the rate limit and is written as
  `caller` into every audit line. Names, e-mail addresses and tokens are never logged.

**Outbound Dataverse connection**

- One app-only connection per process, opened at startup through the `D365Tools.Connection` providers: managed
  identity (default; `AZURE_CLIENT_ID` selects the user-assigned identity), client secret, or federated credential.
  Interactive, device code, username/password and certificate sign-ins are not registered in hosted mode. Outbound
  sign-in uses the public Entra authority; `DVT_MCP_HTTP_AUTHORITY_HOST` only changes inbound token validation.
- A client secret is only referenced as `env:NAME`; the value comes from a Container Apps secret that references
  Key Vault. Keyring references fail. There is no persistent token cache; MSAL keeps app tokens in memory.
- The caller is **not impersonated**: every Dataverse call runs as the application user of the managed identity or
  app registration, so its security roles bound what any caller can see. The per-caller identity only appears in the
  audit trail. On-behalf-of (the caller's own Dataverse permissions) is future work.

**Safeguards**

- All stdio safeguards apply unchanged (toolsets, access policy, row limit, response budget, query validation).
  Metadata is never cached on disk in hosted mode.
- Write tools stay off unless `DVT_MCP_ALLOW_WRITE` is set **and** a write app role is configured
  (`DVT_MCP_HTTP_WRITE_ROLE`); the server refuses to start with writes but without a write role. Write tools are then
  offered only to callers holding that role. Production environments still need `DVT_MCP_ALLOW_PRODUCTION_WRITE`
  (connection guard and tool registration).
- Elicitation is unavailable in stateless mode, so writes always use the confirmation token flow of ADR 0044. The
  token key, the session id and the write rate limit are kept per caller (object id and write permission) in memory;
  the state of at most 10,000 callers is kept, then it is reset, which only invalidates open tokens.
- Requests with an `Origin` header get `403`: the server offers no CORS and must not be reachable from web pages (DNS
  rebinding). Bodies above `DVT_MCP_HTTP_MAX_REQUEST_BYTES` (default 1 MiB) get `413` (Kestrel enforces the same
  limit for chunked bodies). MCP requests are limited per caller in a fixed one-minute window
  (`DVT_MCP_HTTP_RATE_LIMIT`, default 120); rejected requests get `429` with `Retry-After`.
- Logs and audit lines go to standard output as JSON lines; messages and exception messages are redacted with the
  shared secret redactor, stack traces and scopes are not written. Framework categories log from `Warning`.

**Image and infrastructure**

- The image publishes the HTTP host on the ASP.NET Core runtime image `aspnet:11.0-azurelinux3.0-distroless`, pinned by
  digest, exposes 8080 and still runs as user 1654 without secrets.
- The container app gets ingress, **internal by default** (`external_ingress = false`), HTTPS only, target port 8080,
  HTTP probes on `/healthz`, and the non-secret authentication settings as environment variables. A precondition
  rejects a plan without required role or scope. Writes are not exposed as module variables.

**Tests**

- Integration tests run the real host on the ASP.NET Core test server (and once on Kestrel on a free local port) with
  tokens signed by a key generated in the test; nothing calls Entra ID, Azure or Dataverse. They cover health, the
  challenge and metadata, invalid issuer, audience, lifetime, key, unsigned and malformed tokens, missing role, scope
  or object id, MCP initialize, `tools/list` and a tool call with the SDK HTTP client, per-caller write tools, rate
  limit, origin and size limits, and startup failures.

## Consequences

- A team can host one read-only server per Dataverse environment behind Entra ID without distributing secrets.
- What a caller can read is bounded by the application user's security roles, not by the caller's own Dataverse
  permissions; operators must give the application user a narrow role and use the access policy.
- With more than one replica, a confirmation token only works on the replica that issued it (a retry gets a new
  preview); writes are off by default, so this only matters once they are switched on.
- The Streamable HTTP transport and token validation are unverified against real MCP clients and a real tenant until
  an environment exists. The OpenTofu changes are unvalidated until the first CI `tofu validate`.

## Revisit when

- Callers need their own Dataverse permissions (on-behalf-of flow, one connection per caller).
- Writes are enabled with more than one replica (shared token key store or session affinity).
- MCP clients rely on elicitation or multi round-trip requests over HTTP.
- The environment gets public ingress (then front door/WAF and private networking).
