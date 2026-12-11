# 53. On-premises Dynamics 365 with Windows authentication over the Web API

- Status: Accepted
- Date: 2026-12-11

## Context

The tools reach Dataverse through `ServiceClient` and an OAuth token. Dynamics 365 Customer Engagement 9.1
on-premises often has no claims-based authentication: it only accepts Windows authentication (NTLM or Negotiate)
on IIS. `ServiceClient` cannot use that from Linux (its on-premises path needs the WCF organization service and
Windows-only code), and Kerberos needs a reachable KDC, which most developer hosts do not have. The tools must still
work against such servers from Linux, without changing the tools themselves.

## Decision

- **New authentication kind `windows`.** The profile holds the environment URL (organization root, for example
  `http://crm/org`), `username` as `DOMAIN\user` (or a UPN) and a `secretReference` (`env:` or `keyring:`). The
  password never appears in the profile. `http` is allowed for this kind only, because on-premises IIS sites often
  have no TLS; every other kind still requires `https`.
- **Own `IOrganizationServiceAsync2` over the Web API.** `OrganizationWebApiClient` talks to `api/data/v9.1/` with
  `HttpClient`. A `SocketsHttpHandler` carries a `NetworkCredential`; NTLM uses the managed .NET implementation
  (AppContext switch `System.Net.Security.UseManagedNtlm`), so neither `gss-ntlmssp` nor a Kerberos setup is
  required. The connection factory picks an `IServiceConnector` by authentication kind; the guard and capabilities
  are unchanged and run before connecting. No token provider exists for `windows`, so `dvt auth login` reports
  `connection.authentication.kindUnsupported`; `dvt auth whoami` is the connection test.
- **Supported requests** (everything the CLI, MCP server, ALM, configuration data, registration and metadata snapshot
  tools send): Create, Retrieve, RetrieveMultiple (QueryExpression, QueryByAttribute and FetchXML, all as FetchXML),
  Update, Delete (with optimistic concurrency via `If-Match`), Associate, Disassociate, SetState, ExecuteMultiple,
  ExecuteTransaction, WhoAmI, RetrieveVersion, RetrieveEntity, RetrieveAllEntities, RetrieveOptionSet,
  RetrieveMetadataChanges, ExportSolution, ImportSolution, ImportSolutionAsync, PublishXml and PublishAllXml (ADRs 0054
  and 0055 add the customizing requests). Any
  other request fails with `connection.webApi.requestUnsupported` naming it (for example `StageAndUpgradeAsync`,
  which 9.1 does not offer as a Web API action).
- **Mapping.** Entities map to JSON with a per-connection metadata cache (entity set, primary id, column types,
  lookup navigation properties). Lookups are written as `@odata.bind` and cleared with `DELETE .../$ref`, because
  9.1 rejects a null bind. Metadata responses are read reflectively into the SDK metadata types, using
  `@odata.type` for derived types. RetrieveEntity with attributes fetches the option sets of choice, state, status
  and yes/no columns in one extra `$batch`.
- **Batches.** ExecuteTransaction is one `$batch` change set (atomic). ExecuteMultiple runs its requests one after
  another with the SDK fault semantics (`ContinueOnError`, `ReturnResponses`); a GET longer than 2048 characters
  (large FetchXML) is sent inside a `$batch`.
- **Errors.** Web API errors become `FaultException<OrganizationServiceFault>` with the Dataverse error code, so
  callers that inspect fault codes keep working; 401 becomes `connection.windows.authenticationFailed`. New texts are
  English only, as all tool texts are (ADR 0015).
- **Live checks.** `tests/integration/D365Tools.OnPremises.Smoke` (`npm run test:live`) runs against a real server
  when `D365T_LIVE_URL`, `D365T_LIVE_USER` and `D365T_LIVE_PASSWORD` are set and is skipped otherwise. It is not part
  of `check:full`. The hosted MCP server (ADR 0048) keeps its app-only kinds.

## Consequences

- On-premises 9.1 works from Linux with the same tools and the same guard; only the connector differs.
- The request list is closed: a tool that starts sending a new request needs a handler here first.
- .NET refuses NTLM with an empty or whitespace-only password; such accounts cannot sign in.
- ExecuteMultiple costs one round trip per request; `DateOnly` columns are written as UTC date-times.

## Revisit when

- A tool needs a request outside the list, or a server version other than 9.1 must be supported.
- Claims-based (IFD/ADFS) on-premises servers must be supported; they can use the OAuth kinds instead.
- ExecuteMultiple throughput matters enough to map it onto non-atomic `$batch` requests.
