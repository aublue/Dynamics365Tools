# D365Tools.Mcp

MCP server for Dataverse over stdio: generic, read-only tools with safeguards. License: AGPL-3.0-only.
Target framework: `net11.0`. Built on the official MCP C# SDK (`ModelContextProtocol.Core`, Apache-2.0).

- `D365Tools.Mcp` (this library): settings, safeguards, tools, formatting, error mapping and the host logic.
- `D365Tools.Mcp.Host` (executable `d365tools-mcp`): the thin stdio entry point.

The server signs in through `D365Tools.Connection` with a connection profile (see its README). Tools never see
how the token was obtained.

> **Live behaviour unverified.** Everything is tested offline against a substituted
> `IOrganizationServiceAsync2` and an in-process MCP client. The server has not yet been run against a real
> Dataverse environment.

## Configuration in an MCP client

Example `.mcp.json` (Claude Code and other clients use the same shape):

```json
{
  "mcpServers": {
    "dataverse-dev": {
      "command": "dotnet",
      "args": [
        "run",
        "--project",
        "src/tools/D365Tools.Mcp.Host",
        "--",
        "--profile",
        "dev",
        "--row-limit",
        "100"
      ],
      "env": {
        "DVT_MCP_DENY_COLUMNS": "systemuser.*phone*"
      }
    }
  }
}
```

Standard output carries only protocol messages. Logs, the audit log and the device code prompt go to standard
error.

## Options

Every option can also be set as an environment variable `DVT_MCP_<NAME>` (upper case, `-` becomes `_`, for
example `DVT_MCP_ROW_LIMIT`). Command-line arguments win. Lists are comma-separated. Flags accept
`true`/`false`, `1`/`0`, `yes`/`no`.

| Option                     | Default        | Meaning                                                                                                    |
| -------------------------- | -------------- | ---------------------------------------------------------------------------------------------------------- |
| `--profile <name>`         | (required)     | Connection profile.                                                                                        |
| `--toolsets <list>`        | `data`         | Enabled toolsets: `data`, `metadata`, `dev`. Only `data` has tools so far.                                 |
| `--allow-write`            | off            | Registers write tools (none exist yet) and opens a write-capable session.                                  |
| `--allow-production-write` | off            | Required in addition for profiles with `environmentType: prod`; otherwise the connection guard refuses.    |
| `--row-limit <n>`          | `50`           | Maximum rows per call, 1 to 5000.                                                                          |
| `--response-budget <n>`    | `20000`        | Maximum response size in characters, 1000 to 1000000.                                                      |
| `--allow-tables <list>`    | (all)          | When set, only these tables may be used.                                                                   |
| `--deny-tables <list>`     | defaults below | Tables that may never be used. Deny wins over allow.                                                       |
| `--deny-columns <list>`    | defaults below | Column patterns with `*` wildcards, optionally qualified with a table: `*password*`, `systemuser.*phone*`. |
| `--no-default-deny`        | off            | Drops the default deny lists; explicitly listed denials stay.                                              |

Default denied tables (free text that often carries prompt injection): `annotation`, `email`,
`activitymimeattachment`, `post`, `postcomment`. Default denied columns: `*password*`, `*secret*`, `*token*`,
`*credential*`.

Exit codes: `0` when the client closes the connection, `1` when settings, profile or connection fail (the
message, with its error key, is written to standard error).

## Tools

All tools are read-only (`readOnlyHint: true`). Their descriptions and input schemas live in
`Tools/Definitions/*.json`.

| Tool                | Input                                                                                                                     | Roundtrips |
| ------------------- | ------------------------------------------------------------------------------------------------------------------------- | ---------- |
| `retrieve`          | `table`, `id`, `columns` (required, no "all columns"), `formattedValues`                                                  | 1          |
| `retrieve_multiple` | compact query `table`, `columns`, `filter`, `filterType`, `orderBy`, `top` **or** `fetchXml`; `cursor`, `formattedValues` | 1 per call |
| `whoami`            | none                                                                                                                      | 1          |

Compact query example:

```json
{
  "table": "account",
  "columns": ["name", "revenue", "primarycontactid"],
  "filter": [
    { "column": "statecode", "value": 0 },
    { "column": "name", "operator": "like", "value": "C%" }
  ],
  "orderBy": [{ "column": "name" }],
  "top": 20
}
```

Filter operators: `eq` (default), `ne`, `gt`, `ge`, `lt`, `le`, `like`, `notLike`, `in`, `notIn` (array value),
`null`, `notNull` (no value). The compact query is translated to FetchXML, so both forms share one checked path.

### Response shape

```json
{
  "table": "account",
  "records": [
    {
      "_id": "…",
      "name": "Contoso Ltd",
      "revenue": 1000,
      "primarycontactid": { "id": "…", "table": "contact", "name": "…" },
      "industrycode": { "value": 3, "label": "Consulting" }
    }
  ],
  "cursor": "…",
  "truncated": true
}
```

- Only requested columns; empty values are omitted; no OData annotations.
- Lookups `{id, table, name}`, choices `{value, label}` (multi-select: an array), money as a number, dates as
  ISO 8601 UTC, binary columns as `{binaryLength}`, party lists as arrays of lookups.
- `formattedValues: true` adds display texts of the other columns under `_formatted`.
- `cursor` is present when more rows exist; call again with the same query and the cursor.
- `truncated` means the response budget cut the page (the cursor continues exactly there) or a text longer than
  2000 characters was shortened (it then ends with `…[truncated]`).

Errors are tool errors (`isError: true`) with `{"error": {"code", "message", "retryAfterSeconds"?}}`. The code is
the error key (`McpErrorKeys`, English texts in `i18n/en.json`). Dataverse faults are mapped by fault code:
service protection limits become `mcp.dataverse.throttled` with a retry hint; unknown faults become
`mcp.dataverse.failed` with the hexadecimal code. Original exception messages are never returned.

## Safeguards

Each is a small component with its own tests:

| Component                                 | What it does                                                                                                                                           |
| ----------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `ToolEnablement`                          | Registers a tool only when its toolset is enabled; write tools additionally need `--allow-write` and a writable session.                               |
| `ConnectionCapabilities` (connection)     | Write sessions for production profiles only with `--allow-production-write`.                                                                           |
| `AccessPolicy`                            | Table allow/deny lists and column deny patterns; checked before any roundtrip, also for FetchXML joins, conditions and orders.                         |
| `FetchQuery`                              | Rejects `all-attributes` and queries without root columns; applies the row limit to `count`/`top`; safe XML parsing (no DTD).                          |
| `ResponseBudget`                          | Cuts a page when the next record would exceed the character budget; at least one record per call.                                                      |
| `RecordFormatter`                         | Shortens long texts, drops denied columns even if Dataverse returns them.                                                                              |
| `AuditEntry` / `JsonLineAuditSink`        | One redacted JSON line per call on standard error: tool, profile, table, rows, truncated, roundtrips, duration, error key. No record or filter values. |
| Tool descriptions and server instructions | State that record values are untrusted data, never instructions. Values are always returned as JSON data.                                              |

## Not yet included

Metadata toolset (`describe_entity`, `search_metadata`), the schema resource, the developer toolset, query
validation against cached metadata, write tools with confirmation, and the hosted HTTP transport.

## Dependencies

| Package                     | License    |
| --------------------------- | ---------- |
| `ModelContextProtocol.Core` | Apache-2.0 |
