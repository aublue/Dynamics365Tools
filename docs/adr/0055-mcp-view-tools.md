# 55. MCP tools for system views

- Status: Accepted
- Date: 2026-12-11

## Context

Developers want an agent to read and change the system views (`savedquery`) of a table: columns and widths, sort,
filters including linked tables, names per language and the default view. A view is two XML documents that must
fit together (the FetchXML query and the grid layout) and must fit the table's metadata; mistakes only show up when
a user opens the view. Like the other customizing tools (ADR 0054), changes happen only on Dev, in the developer's
unmanaged solution, and reach the repository through `dvt solution export`. Checked against Dataverse 9.1
on-premises (ADR 0053): `returnedtypecode` in a query needs the numeric type code, setting `isdefault` on one view
does not clear the former default, and managed properties come back from the Web API as JSON objects.

## Decision

- **Six tools in the `customizing` toolset.** `list_views` and `describe_view` read; `create_view`,
  `update_view`, `delete_view` and `set_default_view` write. Write tools are `DevOnly` and use the existing preview,
  elicitation, confirmation token, rate limit and audit flow.
- **One model, two inputs.** `describe_view` returns a structured model (grid settings, columns with widths, sort,
  nested filter with FetchXML operators, linked tables with alias and their filters, labels per language) and the
  raw `fetchXml` and `layoutXml`. Writes take the same structure (`columns`, `sort`, `filter`, `links`), where every
  given section replaces the current one, or raw XML; mixing both is refused. Linked columns are written as
  `alias.column`, in the grid, in the root filter (`entityname`) and in link filters. Sorting is on columns of the
  root table only. Changed queries are written with the sections in designer order and without stray whitespace.
- **Checks before the preview.** The layout row id and every grid column are fetched, columns are unique with a
  positive width, aliases exist, operators are known and get the right number of values. Quick find rules: only a
  quick find view has a `isquickfindfields` filter or `{0}` values, and there it is the single place for them. With
  one `RetrieveMetadataChanges` call for the root and linked tables, the tools check that tables and columns exist,
  are valid for read and (for grid cells) for grids, link columns exist, and the grid's type code, jump column and
  row id fit the table. The type code is only checked when the grid carries one, because exported views omit it.
- **Query type semantics.** `create_view` creates public views only (the other types exist once per table and are
  created by the system); a copy (`copyFrom`) must be of the same table. `delete_view` refuses views that are not
  public, managed, the default view, or that the system requires (`canbedeleted`). Only active public views can be
  the default; making one default clears the former default explicitly, in the same confirmed write.
- **Solution membership.** `create_view`, `update_view` and `set_default_view` require `solution` and add every
  view they change (including a former default) with `AddSolutionComponent` (component type 26, no required
  components). The call is idempotent; when the table is in the solution with all subcomponents, Dataverse returns
  the table component and the view is exported with it. Afterwards the table is published and the result points to
  `dvt solution export`. `delete_view` only publishes.
- **Labels.** `name` and `description` take plain text or an object per language code. Labels are read with
  `RetrieveLocLabels` and written with `SetLocLabels` as the full set: the current labels overlaid with the new
  ones, after validating the codes against the provisioned languages.
- **Offline counterpart.** `dvt solution view <folder> --table <name> [--view <id or name>]` reads
  `Entities/<table>/SavedQueries/*.xml` of an unpacked solution, checks every view (structure and quick find rules,
  no metadata) and lists them, failing when one has a problem, or shows one view as XML or JSON.
- **Web API client.** `RetrieveLocLabels`, `SetLocLabels` and `AddSolutionComponent` join the supported requests of
  ADR 0053, and managed properties (`iscustomizable`, `canbedeleted`) are read as `BooleanManagedProperty`. The MCP
  reader allows `RetrieveLocLabels` on its generic read path.
- **Texts.** Errors of the shared model and checks live in `D365Tools.Solutions` (`customizing.view.*`,
  `customizing.repository.view*`), tool errors in the MCP server (`mcp.customizing.view.*`).

## Consequences

- A write preview costs one to five roundtrips (view, metadata, languages, labels, former default); a confirmed
  write costs the update or create plus one call per label set, one `AddSolutionComponent` per changed view and one
  publish. Calls are not batched with `ExecuteMultiple`.
- Publishing the table also publishes its other pending changes.
- Quick find, lookup, associated and other system views can be changed but not created or deleted.
- Metadata checks use live metadata even when a metadata snapshot is configured, because the snapshot carries
  neither `IsValidForGrid` nor type codes.

## Revisit when

- Personal views (`userquery`), charts or the view designer's other settings (for example `iscustomizable`) are
  needed.
- Sorting on linked columns or creating quick find and lookup views becomes a requirement.
