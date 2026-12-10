# 44. MCP write tools with two-step confirmation and the developer toolset

- Status: Accepted
- Date: 2026-12-10

## Context

[ADR 0020](0020-mcp-server.md) made the MCP server read-only by default and required confirmation, limits and an
audit trail before any write. An agent that calls a write tool can be steered by prompt injection from record
contents, so a write must be visible to and approved by the human before it happens, must be bound to exactly what
was shown, and must never reach a production environment by accident. Developers also need a few read-only
diagnostics (identity, solutions, plug-in trace logs) without switching tools. No Dataverse environment was
available; everything is tested against substituted services and an in-process MCP client.

## Decision

**Write tools** (`create`, `update`, `delete`, `associate`, `disassociate`, toolset `data`)

- Registered only with `--allow-write` and a write-capable session. For production profiles the connection guard
  and the tool registration both additionally require `--allow-production-write`; the write tools check the same
  conditions again at call time.
- Every call checks the access policy first, then the metadata (table and columns exist, with suggestions;
  the column may be set by the operation, using the create/update validity of the metadata; the value fits the
  column type; choice values are known options; lookup targets are allowed tables of the lookup). Writes always
  use metadata, independent of `--no-query-validation`.
- One record per call. There is no multi-row write tool; `associate`/`disassociate` take exactly one related
  record. Bulk changes stay out of the server until there is a separate decision with its own safeguards.

**Two-step confirmation**

- Preferred: MCP form elicitation. When the client advertises it, the first call shows the user the change set
  (operation, table, id, record name, values, environment host, environment type, profile) with a required yes/no
  field; only an accepted dialog with yes executes, in the same call. Decline or cancel writes nothing.
- Fallback (client without form elicitation, or a failing elicitation request): the first call returns the
  preview and a confirmation token; the second call with the same arguments plus the token executes.
- Update and delete previews read the record's primary name with one minimal retrieve (only that column, none when
  it is denied), which also proves the record exists. Create and relationship previews cost no roundtrip.
- Tokens: random nonce plus expiry, signed with HMAC-SHA256 over nonce, expiry, tool name, a SHA-256 hash of the
  canonical arguments (sorted properties, token excluded) and a random session id. The 32-byte key is random per
  session and lives only in memory. Tokens expire after 5 minutes, work once, and are never logged or audited.
  Changed arguments, another tool, another session or a forged token fail with one error key, so the error does not
  help to probe the signature.

**Rate limit and audit**

- Executed writes per session are limited within a sliding minute (`--write-rate-limit`, default 30, at most 600);
  previews do not count. The error carries a retry hint.
- Write audit lines add operation, record id, changed column names (never values), stage (`preview`, `execute`,
  `declined`) and confirmation method (`token`, `elicitation`), also for failed calls.

**Developer toolset** (`--toolsets dev`, read-only)

- `whoami` (also in `data`), `list_solutions` (visible solutions: unique name, version, managed, publisher unique
  name) and `plugin_trace_tail` (newest trace rows, filters by type name, correlation id and start time; the trace
  table must be allowed, denied columns are left out; capped by row limit and response budget). Fixed system columns
  are not checked against the metadata.

## Consequences

- An injected instruction cannot write silently: the human sees each change before it runs, either in the client
  dialog or as a preview the agent must relay before it can confirm.
- The token flow still relies on the agent relaying the preview; clients with elicitation get the stronger path.
- Writes to tables missing from a metadata snapshot are impossible while the snapshot is used.
- Live behaviour of writes, elicitation with real clients and the trace and solution queries is unverified until an
  environment is available.

## Revisit when

- Bulk changes are needed (then a separate tool with per-batch preview, limits and `ExecuteMultiple`).
- The hosted HTTP transport arrives (then the session id must follow the MCP session, and tokens may need a shared
  key store).
- Clients support URL elicitation or richer confirmation forms.
