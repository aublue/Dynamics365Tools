# 35. MCP defaults, metadata cache and schema resources

- Status: Accepted
- Date: 2026-12-10

## Context

[ADR 0020](0020-mcp-server.md) fixed the shape of the MCP server. The first version chose several defaults
without recording them, and agents still guessed logical names, which costs a failed Dataverse roundtrip per
typo. The server needs metadata for search, descriptions and checks, but loading metadata on every call is
slow and large. No environment was available, so live metadata access is built from the public SDK
documentation and tested only against substituted responses.

## Decision

**Defaults of the first version (kept)**

- Read-only; default deny tables `annotation`, `email`, `activitymimeattachment`, `post`, `postcomment` and
  column patterns `*password*`, `*secret*`, `*token*`, `*credential*`, because free text carries prompt
  injection and secrets. `--no-default-deny` drops only the defaults.
- Response budget 20 000 characters, texts cut at 2000 characters, 50 rows per call.
- A throttling fault without `Retry-After` is reported with a retry hint of 30 seconds.
- The compact JSON query is translated to FetchXML, so both forms share one checked path.
- The paging cursor is opaque base64url JSON: Dataverse page, paging cookie, rows of the page already returned
  (when the budget cut it) and page size.
- `whoami` stays in the `data` toolset: it is read-only, small and answers "who am I and may I write".

**Metadata**

- Toolset `metadata` with `describe_table`, `search_metadata` (fuzzy over logical and display names with a score)
  and `list_choices`. Results respect the access policy: blocked tables and columns are never listed or suggested.
- One source abstraction: live (`RetrieveMetadataChanges` for an index of names, display names and column types;
  `RetrieveEntity` for one table; `RetrieveOptionSet` for a global choice) or a local snapshot in the generator
  format (`--metadata-snapshot`). The compact model is the MCP server's own; the snapshot model and reader
  settings come from the generators project, which the server references (both AGPL).
- Cache per process and profile with a time to live (`--metadata-ttl`, default 900 s). A refresh of live
  metadata sends the last server version stamp and applies only the changes and deletions; an expired stamp
  falls back to a full load. Only tables reported as changed are described again.
- Optional disk cache of the index (`--metadata-disk-cache`) under the XDG cache directory, keyed by a hash of
  profile and environment URL, readable by the user only; it holds no record data.

**Query pre-validation** (default on, `--no-query-validation` to switch off)

- `retrieve` and `retrieve_multiple` check tables, columns (also in joins, orders and conditions), operators
  and values against the index after the access policy and before any data roundtrip. Unknown names return
  up to three suggestions by edit distance (a swap of neighbouring letters counts as one edit), also as a
  `suggestions` array in the error.

**Schema resources** (with the `metadata` toolset): `dataverse://schema` lists the allowed tables,
`dataverse://schema/<table>` is the description of `describe_table`; both are cut to the response budget.

## Consequences

- A typo costs no data roundtrip; with live metadata the first call per time to live may cost one metadata call.
- A snapshot is strict: tables it does not contain are unknown while validation is on.
- Live metadata, delta handling and fault codes are unverified until an environment is available.

## Revisit when

- The live index is too large or slow for big environments (then index tables only and load columns on demand).
- A third component needs the snapshot model (then extract a shared metadata project).
- Clients use resource templates well enough to drop the per-table resource list.
