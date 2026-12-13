# D365Tools.Mcp

MCP server for Dataverse over stdio: generic tools with safeguards, read-only unless writes are switched on. License: AGPL-3.0-only.
Target framework: `net11.0`. Built on the official MCP C# SDK (`ModelContextProtocol.Core`, Apache-2.0).

- `D365Tools.Mcp` (this library): settings, safeguards, tools, formatting, error mapping and the host logic.
- `D365Tools.Mcp.Host` (executable `d365tools-mcp`): the thin stdio entry point.
- `D365Tools.Mcp.Http` (executable `d365tools-mcp-http`): the hosted server over Streamable HTTP with Entra ID
  authentication and an app-only Dataverse connection; see its README and ADR 0048.

The server signs in through `D365Tools.Connection` with a connection profile (see its README). Tools never see
how the token was obtained.

> **Live verification.** Verified against Dynamics 365 CE 9.1 on-premises with Windows authentication by the smoke
> tests in `tests/integration/D365Tools.OnPremises.Smoke`: the customizing tools (ribbon export and import, labels,
> external values), the view tools, the form tools (with the rendered position of changed controls checked in a
> browser) and `capture_screenshot` (form, tab, control with mask, view with masked column, command bar, dashboard,
> German interface). The connection underneath (metadata, CRUD, batches) is covered by the same smoke tests.
> **Not** verified live yet: Dataverse online and the hosted HTTP server with Entra ID.
> Everything is also tested offline against a substituted `IOrganizationServiceAsync2` and an in-process MCP client.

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

| Option                             | Default        | Meaning                                                                                                    |
| ---------------------------------- | -------------- | ---------------------------------------------------------------------------------------------------------- |
| `--profile <name>`                 | (required)     | Connection profile.                                                                                        |
| `--toolsets <list>`                | `data`         | Enabled toolsets: `data`, `metadata`, `dev`, `customizing`, `screenshots`.                                 |
| `--allow-write`                    | off            | Registers the write tools and opens a write-capable session.                                               |
| `--allow-production-write`         | off            | Required in addition for profiles with `environmentType: prod`; otherwise the connection guard refuses.    |
| `--row-limit <n>`                  | `50`           | Maximum rows per call, 1 to 5000.                                                                          |
| `--response-budget <n>`            | `20000`        | Maximum response size in characters, 1000 to 1000000.                                                      |
| `--allow-tables <list>`            | (all)          | When set, only these tables may be used.                                                                   |
| `--deny-tables <list>`             | defaults below | Tables that may never be used. Deny wins over allow.                                                       |
| `--deny-columns <list>`            | defaults below | Column patterns with `*` wildcards, optionally qualified with a table: `*password*`, `systemuser.*phone*`. |
| `--no-default-deny`                | off            | Drops the default deny lists; explicitly listed denials stay.                                              |
| `--metadata-snapshot <dir>`        | (live)         | Reads metadata from a snapshot folder in the generator format instead of the environment.                  |
| `--metadata-ttl <seconds>`         | `900`          | How long cached metadata is used before it is refreshed, 0 to 86400.                                       |
| `--metadata-disk-cache`            | off            | Also keeps the live metadata index in `$XDG_CACHE_HOME/d365tools/mcp-metadata/` (user-readable only).      |
| `--no-query-validation`            | off            | Skips the metadata check of `retrieve` and `retrieve_multiple` (writes are always checked).                |
| `--write-rate-limit <n>`           | `30`           | Executed writes per session within any minute, 1 to 600. Previews do not count.                            |
| `--project-root <dir>`             | (none)         | Project folder that `capture_screenshot` saves to (`docs/screenshots/`); without it nothing is saved.      |
| `--screenshot-budget <n>`          | `800000`       | Largest PNG in a tool response in bytes, 50000 to 5000000; larger screenshots are scaled down.             |
| `--screenshot-rate-limit <n>`      | `10`           | Screenshots per session within any minute, 1 to 120.                                                       |
| `--allow-production-screenshots`   | off            | Allows screenshots of profiles with `environmentType: prod`.                                               |
| `--browser-host-address <ip>`      | (DNS)          | Address the screenshot browser connects to instead of resolving the environment host (labs without DNS).   |
| `--browser-idle-timeout <seconds>` | `300`          | The screenshot browser closes after this time without a capture, 30 to 3600.                               |
| `--browser-memory-limit <mb>`      | `1536`         | The screenshot browser restarts after a capture when its processes use more, 256 to 16384 (Linux).         |

Default denied tables (free text that often carries prompt injection): `annotation`, `email`,
`activitymimeattachment`, `post`, `postcomment`. Default denied columns: `*password*`, `*secret*`, `*token*`,
`*credential*`.

Exit codes: `0` when the client closes the connection, `1` when settings, profile or connection fail (the
message, with its error key, is written to standard error).

`d365tools-mcp browser install` installs the Firefox build of the screenshot tool (see below) and ends.

## Tools

Read tools carry `readOnlyHint: true`; write tools carry `destructiveHint: true`. Descriptions and input schemas
live in `Tools/Definitions/*.json`.

| Tool                | Input                                                                                                                     | Roundtrips |
| ------------------- | ------------------------------------------------------------------------------------------------------------------------- | ---------- |
| `retrieve`          | `table`, `id`, `columns` (required, no "all columns"), `formattedValues`                                                  | 1          |
| `retrieve_multiple` | compact query `table`, `columns`, `filter`, `filterType`, `orderBy`, `top` **or** `fetchXml`; `cursor`, `formattedValues` | 1 per call |
| `whoami`            | none                                                                                                                      | 1          |
| `describe_table`    | `table`, `columns` (filter), `includeOptions`, `includeRelationships`                                                     | 0 warm     |
| `search_metadata`   | `query`, `table` (only its columns), `top` (default 10, at most 50)                                                       | 0 warm     |
| `list_choices`      | `table` and `column`, **or** `optionSet`                                                                                  | 0 warm     |

| `list_solutions` | `name` (part of the unique name), `managed` | 1 |
| `plugin_trace_tail` | `typeName` (part), `correlationId`, `since` (ISO 8601), `top` (default 10, at most the row limit) | 1 |

`retrieve`, `retrieve_multiple` and `whoami` form the `data` toolset; `describe_table`, `search_metadata` and
`list_choices` form the `metadata` toolset; `whoami`, `list_solutions` and `plugin_trace_tail` form the read-only
`dev` toolset. `list_solutions` returns `uniqueName`, `version`, `managed` and `publisher` of the visible solutions.
`plugin_trace_tail` returns the newest plug-in trace rows (the trace table must be allowed by the access policy;
denied columns are left out; trace texts are untrusted data). Metadata tools are served from the metadata cache: with a cold
cache a call costs at most one index load plus one table (or choice) load, with a warm cache none.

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

### Write tools

With `--allow-write` (and `--allow-production-write` for production profiles) the `data` toolset also offers:

| Tool           | Input                                                                    | Preview roundtrips | Write roundtrips |
| -------------- | ------------------------------------------------------------------------ | ------------------ | ---------------- |
| `create`       | `table`, `values`                                                        | 0                  | 1                |
| `update`       | `table`, `id`, `values`                                                  | 1 (name)           | 1                |
| `delete`       | `table`, `id`                                                            | 1 (name)           | 1                |
| `associate`    | `table`, `id`, `relationship`, `relatedTable`, `relatedId` (exactly one) | 0                  | 1                |
| `disassociate` | as `associate`                                                           | 0                  | 1                |

Every write tool also accepts `confirmationToken`. Values: text as string, whole numbers and choices as number
(a known option), decimal, double and money as number, yes/no as boolean, dates as ISO 8601 string (UTC unless an
offset is given), unique identifiers as string, multi-select choices as number array, lookups as
`{"table": "contact", "id": "…"}` (or only the id for single-target lookups), `null` clears a column. Images, files
and other column types are not writable. `associate`/`disassociate` accept one-to-many and many-to-many
relationships of `table`; for one-to-many the lookup column on the related table must not be denied.

Every write takes two steps:

1. The first call checks everything (access policy, metadata, read-only columns, value types) and, for `update` and
   `delete`, reads the record's primary name. If the client supports MCP form elicitation, the user sees the change
   set in a dialog with a required yes/no field; yes executes in the same call, anything else writes nothing
   (`mcp.write.declined`). Otherwise the call returns a preview and a token:

   ```json
   {
     "status": "confirmationRequired",
     "preview": {
       "operation": "update",
       "table": "account",
       "id": "…",
       "name": "Contoso Ltd",
       "values": { "name": "Fabrikam" },
       "environment": "contoso.crm4.dynamics.com",
       "environmentType": "dev",
       "profile": "dev"
     },
     "confirmationToken": "…",
     "expiresAt": "2026-12-10T12:05:00Z"
   }
   ```

2. After the user approved the preview, the agent calls the tool again with exactly the same arguments plus
   `confirmationToken`. The result is `{"status": "executed", "operation", "table", "id"}`.

There is no multi-row write tool. Decisions are recorded in ADR 0044.

### Customizing tools

The `customizing` toolset changes customizations of the developer's own unmanaged solution on a **Dev** profile
(ADR 0054). Read tools work everywhere; write tools are only offered with `--allow-write` on a profile of type `dev`
and refuse any other profile at call time (`mcp.customizing.devOnly`). Writes use the same preview, elicitation and
confirmation token flow as the data write tools and publish what they changed; the result names what was published
and reminds to bring the change into the repository with `dvt solution export`.

| Tool                  | Input                                                                                                           | Roundtrips                                  |
| --------------------- | --------------------------------------------------------------------------------------------------------------- | ------------------------------------------- |
| `describe_labels`     | `table` and `column`, **or** `optionSet`                                                                        | 2                                           |
| `ribbon_export`       | `table`, `solution`, `includeMergedCommands`                                                                    | 1, plus 1 with merged commands              |
| `ribbon_import`       | `table`, `solution`, `ribbonDiffXml`                                                                            | preview 1-2; write 4                        |
| `set_labels`          | `table` and `column`, **or** `optionSet`; `displayName`, `description` (`{"1031": "…"}`), `options`, `solution` | preview 2-3; write 1 per change + 1 publish |
| `set_external_values` | `table` and `column`, **or** `optionSet`; `solution`, `values` (`[{"value": 1, "externalValue": "A"}]`)         | preview 1; write 4                          |

- `describe_labels` returns the display name and description of a column in every language, the provisioned
  languages, and per option the value, labels, descriptions and external value.
- `ribbon_export` returns the table's `RibbonDiffXml` as stored in the solution; `includeMergedCommands` adds the
  command ids of the table's full (merged) ribbon. A ribbon larger than the response budget fails with
  `mcp.customizing.responseTooLarge` instead of being cut.
- `ribbon_import` checks the XML (well-formed, no DTD, required sections, unique ids, defined labels), that every
  referenced command and rule is defined in the diff or in the table's merged ribbon, and that every
  `$webresource:` exists. It then imports only the table with its new ribbon into the solution; columns, forms and
  views of the table are not part of the import and stay as they are. The given XML replaces the whole ribbon.
- `set_labels` accepts only provisioned language codes (`mcp.customizing.languageNotProvisioned`) and changes only
  the given languages; the other languages keep their text.
- `set_external_values` sets or (with `""`) clears external values of several options at once, for local and global
  choices. Dataverse 9.1 has no message for this, so the tool imports the choice through the solution.

System views (ADR 0055) are in the same toolset:

| Tool               | Input                                                                                                                                     | Roundtrips                                    |
| ------------------ | ----------------------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------- |
| `list_views`       | `table`, `queryType`                                                                                                                      | 2                                             |
| `describe_view`    | `view`                                                                                                                                    | 3                                             |
| `create_view`      | `table`, `solution`, `name`, `description`, `copyFrom`, `columns`, `sort`, `filter`, `links` **or** `fetchXml` + `layoutXml`, `isDefault` | preview 1-4; write 3-6                        |
| `update_view`      | `view`, `solution`, `name`, `description`, `columns`, `sort`, `filter`, `links` **or** `fetchXml`/`layoutXml`, `isDefault`                | preview 2-5; write 2-6                        |
| `delete_view`      | `view`                                                                                                                                    | preview 1; write 2                            |
| `set_default_view` | `view`, `solution`                                                                                                                        | preview 2; write 3, plus 2 per former default |

- `describe_view` returns the grid settings, the columns with widths, sort, filter (nested, with FetchXML operators),
  linked tables with aliases, name and description per language, and the raw `fetchXml` and `layoutXml`. The
  structured sections have the shape of the `update_view` arguments: each given section replaces the current one.
- Every write checks the result before the preview: grid columns are fetched (linked columns as `alias.column`), the
  columns exist and are valid for read and for grids, the grid's type code, jump column and row id fit the table,
  operators get the right number of values, and only the quick find view has the quick find filter with `{0}`.
- `create_view` creates public views only; `delete_view` refuses other query types, managed views, the default view
  and views the system requires. `set_default_view` (or `isDefault`) clears the former default explicitly.
- Changed and created views are added to the developer solution with `AddSolutionComponent`; the table is published.
- `dvt solution view <folder> --table <name> [--view <id or name>]` lists and checks the views of a table in an
  unpacked solution offline (structure only, no metadata), or shows one view.

Forms (ADR 0056) are in the same toolset:

| Tool            | Input                            | Roundtrips                               |
| --------------- | -------------------------------- | ---------------------------------------- |
| `list_forms`    | `table`, `type`                  | 2                                        |
| `describe_form` | `form`, `tab`, `formXml`         | 2                                        |
| `update_form`   | `form`, `solution`, `operations` | preview 2-3, plus 1 per subgrid; write 3 |

- `describe_form` returns the header, the tabs with their column widths, and per section the layout the Unified
  Interface renders (`columns`: each section column lists its controls from the top; `table`: rows stay aligned,
  used as soon as a cell spans columns), the rendered column count and every control with kind, bound column,
  label and its rendered `column` and `row` (1-based), or `state` `hidden`/`dropped`. An ASCII map of the form and
  problems (duplicate ids, cells the client never renders, unknown columns) come with it. Tabs and sections without
  a name are named by their id.
- `update_form` applies `operations` in order: `addField`, `addSubgrid`, `addSpacer`, `moveControl`,
  `removeControl`, `setControl`, `addSection`, `updateSection`, `moveSection`, `removeSection`, `addTab`,
  `updateTab`, `moveTab`, `removeTab`. A control goes `before` or `after` another one (directly above or below it,
  in the same rendered column) or `at` a section position (`{"section": "main", "column": 2, "row": 1}`, the
  coordinates of `describe_form`; without `row` at the end of the column, without `column` at the end of the
  section). Every placement is checked against the rendered layout. The preview shows each changed section before
  and after as an ASCII grid, the final positions of added and moved controls (`placed`) and the controls that moved
  because of the change (`shifted`).
- Cell ids and unique ids are generated; the control class follows the column type and format; columns must exist
  and be valid for forms; the last control of a required column is only removed with `allowRequired`; events and
  libraries are not touched. Main, quick create and quick view forms can be changed.
- The form is added to the developer solution (component type 60) and the table is published.
- `dvt solution form <folder> --table <name> [--form <id or name>]` lists and checks the forms of a table in an
  unpacked solution offline, or prints the map of one form.

### Screenshot tool

The `screenshots` toolset (ADR 0060) has one read-only tool, `capture_screenshot`, offered only by the stdio server
(`d365tools-mcp`); the hosted HTTP server never offers it.

| Input               | Meaning                                                                                                                      |
| ------------------- | ---------------------------------------------------------------------------------------------------------------------------- |
| `target`            | `form`, `view`, `dashboard`, `webResource`, `customPage` or `page` (required)                                                |
| `table`             | Table of a form or view (checked against the access policy and the metadata)                                                 |
| `id`, `formId`      | Record (without: the new form) and form of a `form` target                                                                   |
| `viewId`            | System view of a `view` target (without: the default view)                                                                   |
| `dashboardId`       | Dashboard (without: the default dashboard)                                                                                   |
| `webResource`       | Name of a web resource (a PCF control is captured on the form that hosts it, with `control`)                                 |
| `pageName`          | Name of a custom page                                                                                                        |
| `parameters`        | Query parameters of a `page` target on `main.aspx` (never another URL; `forceUCI` and `appid` are reserved)                  |
| `appId`             | Model-driven app to open the page in                                                                                         |
| `tab`, `section`    | Tab to select (and crop to) and section to crop to, by name                                                                  |
| `control`           | Control to crop to: a field, a subgrid or another control by name                                                            |
| `commandBar`        | Crop to the command bar of the page                                                                                          |
| `scope`             | `element` (default: the cropped part, or the viewport), `viewport` or `fullPage`                                             |
| `width`, `height`   | Viewport, default 1600 x 1000                                                                                                |
| `language`          | Interface language (LCID, must be provisioned); switches the user setting for the capture and restores it; Dev profiles only |
| `timeoutSeconds`    | Time for loading and settling, 5 to 300, default 60                                                                          |
| `mask`              | Columns painted black (fields on forms, header fields, grid columns)                                                         |
| `showNotifications` | Keep the notification banner (hidden by default)                                                                             |
| `save`, `name`      | Save to `docs/screenshots/<name>.png` and `.json` below `--project-root`; the default name is derived from the target        |
| `solutions`         | Solutions whose versions go into the metadata file when saving                                                               |

- The response is a short JSON text (relative URL, image size, `stable`, masked columns, saved paths) followed by the
  PNG as MCP image content, scaled down to `--screenshot-budget`. The saved file keeps the full resolution.
- Waiting: the page's ready element, then no running request and no visible progress indicator for half a second; a
  page that does not settle in time is captured anyway with `"stable": false`.
- Columns the access policy denies are always masked; when the primary name column is masked, the record title is too.
  Screenshots can still show personal data in places the mask does not know (timeline, images, web resources); use
  test data in the environment, mask the rest and review an image before committing it.
- The metadata file names the profile, environment type, host and organization (never credentials), the target, the
  solution versions, the commit of the project and the UTC time.
- Guards: production profiles need `--allow-production-screenshots`; at most `--screenshot-rate-limit` captures per
  minute; every call is audited like other tools. Saving checks that `docs` and `docs/screenshots` and the files are
  not links and stay inside the project root.
- Browser: one headless Firefox per server process, started on the first capture, closed after
  `--browser-idle-timeout` and restarted above `--browser-memory-limit`. It is driven by Playwright through the Node.js
  on the machine (`DVT_BROWSER_NODE`, `PLAYWRIGHT_NODEJS_PATH` or `node` on `PATH`) and installed once with
  `d365tools-mcp browser install` (download of the pinned Firefox build into the Playwright cache). Every request of
  the page goes through the server's authenticated client; only icon fonts from the Microsoft CDN load directly, all
  other hosts are blocked.
- Authentication: on-premises profiles with Windows authentication (NTLM, ADR 0053). Online profiles are not supported
  yet and get a clear error.

## Metadata

Metadata comes from the environment (live) or from a snapshot folder (`--metadata-snapshot`, the format of the
generators, see ADR 0031). Live metadata is read with `RetrieveMetadataChanges` (an index of table and column
names, display names and types), `RetrieveEntity` (one table) and `RetrieveOptionSet` (one global choice).
The cache keeps everything for `--metadata-ttl` seconds; a refresh sends the last server version stamp and
applies only what changed. Live metadata access is verified on on-premises 9.1 and unverified on Dataverse online.

`describe_table` returns, for example:

```json
{
  "table": "account",
  "displayName": "Account",
  "entitySet": "accounts",
  "primaryId": "accountid",
  "primaryName": "name",
  "columns": [
    {
      "name": "name",
      "type": "string",
      "displayName": "Account Name",
      "required": "applicationRequired"
    },
    { "name": "createdon", "type": "dateTime", "displayName": "Created On", "readOnly": true },
    {
      "name": "primarycontactid",
      "type": "lookup",
      "displayName": "Primary Contact",
      "targets": ["contact"]
    }
  ]
}
```

Large tables are cut to the response budget (`truncated`, `omittedColumns`); ask for fewer `columns`.

### Query pre-validation

Before a data roundtrip, `retrieve` and `retrieve_multiple` check every table and column (also joins, orders
and conditions) against the metadata, and that filter operators and values fit the column type (`like` on text
only, no `gt` on lookups, numbers for numeric columns ...). A typo fails without any data roundtrip:

```json
{
  "error": {
    "code": "mcp.metadata.columnUnknownSuggest",
    "message": "The column nmae does not exist in table account. Did you mean name? (mcp.metadata.columnUnknownSuggest)",
    "suggestions": ["name"]
  }
}
```

With a snapshot, tables that are not in the snapshot count as unknown; use `--no-query-validation` if needed.

### Schema resources

With the `metadata` toolset the server offers MCP resources: `dataverse://schema` (the logical names of all
allowed tables) and `dataverse://schema/<table>` (the `describe_table` description without choice values and
relationships), listed through `resources/list` and the template `dataverse://schema/{table}`. Blocked tables
do not exist as resources. Both are cut to the response budget.

## Safeguards

Each is a small component with its own tests:

| Component                                 | What it does                                                                                                                                                                                                                                                     |
| ----------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `ToolEnablement`                          | Registers a tool only when its toolset is enabled; write tools additionally need `--allow-write`, a writable session and, for production, `--allow-production-write`; write tools check this again on every call.                                                |
| `ConnectionCapabilities` (connection)     | Write sessions for production profiles only with `--allow-production-write`.                                                                                                                                                                                     |
| `ChangeSet` / `ValueConverter`            | Before any write: access policy, unknown columns (with suggestions), columns not settable by create or update, value types, known choice values, allowed lookup targets.                                                                                         |
| `WriteTool` / `ElicitationChannel`        | Two-step confirmation: elicitation dialog when the client supports forms, otherwise preview plus confirmation token. Nothing is written before approval.                                                                                                         |
| `ConfirmationTokens`                      | HMAC-SHA256 signed, single use, 5 minutes, bound to tool, argument hash and session; random key per session in memory only; never logged.                                                                                                                        |
| `WriteRateLimiter`                        | At most `--write-rate-limit` executed writes per session within any minute; the error carries `retryAfterSeconds`.                                                                                                                                               |
| `CaptureScreenshotTool`                   | Screenshots only with a browser (stdio server), never of production without `--allow-production-screenshots`, language switches on Dev only, at most `--screenshot-rate-limit` per minute, denied columns masked, saving only below `--project-root`.            |
| One record per call                       | No multi-row write tool; `associate`/`disassociate` link exactly one related record.                                                                                                                                                                             |
| `AccessPolicy`                            | Table allow/deny lists and column deny patterns; checked before any roundtrip, also for FetchXML joins, conditions and orders.                                                                                                                                   |
| `FetchQuery`                              | Rejects `all-attributes` and queries without root columns; applies the row limit to `count`/`top`; safe XML parsing (no DTD).                                                                                                                                    |
| `ResponseBudget`                          | Cuts a page when the next record would exceed the character budget; at least one record per call.                                                                                                                                                                |
| `RecordFormatter`                         | Shortens long texts, drops denied columns even if Dataverse returns them.                                                                                                                                                                                        |
| `AuditEntry` / `JsonLineAuditSink`        | One redacted JSON line per call on standard error: tool, profile, table, rows, truncated, roundtrips, duration, error key; for writes also operation, record id, changed column names, stage and confirmation method. No record values, filter values or tokens. |
| Tool descriptions and server instructions | State that record values are untrusted data, never instructions. Values are always returned as JSON data.                                                                                                                                                        |

## Not yet included

Bulk writes, the further developer tools (solution layers, dependencies, plug-in steps, system jobs, form XML,
environment variables). Defaults and metadata decisions are recorded in ADR 0035, write tools and the developer
toolset in ADR 0044, the hosted HTTP server in ADR 0048.

## Dependencies

| Package                                              | License                                      |
| ---------------------------------------------------- | -------------------------------------------- |
| `ModelContextProtocol.Core`                          | Apache-2.0                                   |
| `Microsoft.Playwright` (through `D365Tools.Browser`) | MIT; its driver `playwright-core` Apache-2.0 |
