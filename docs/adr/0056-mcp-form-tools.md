# 56. MCP tools for forms, placed where the client renders them

- Status: Accepted
- Date: 2026-12-13

## Context

Developers want an agent to read and change the forms of a table: add a column next to another one, move controls,
add sections and tabs, change labels and visibility. A form is one XML document (`systemform.formxml`): tabs with
columns, sections with rows of cells, a header and a footer. What a user sees is not the XML grid: the Unified
Interface (UCI) has its own layout rules, and a cell that looks right in the XML can end up in another column, below
other controls, or not shown at all. An agent that edits the XML blindly misplaces controls. Like the other
customizing tools (ADR 0054, ADR 0055), changes happen only on Dev, in the developer's unmanaged solution, and reach
the repository through `dvt solution export`.

The layout rules below were measured on Dataverse 9.1 on-premises (ADR 0053), UCI in Firefox at 1600 pixels: forms
with known XML were published and the rendered boxes of every section and control were read from the page (six
probe forms, kept as `tests/fixtures/forms/uci-probe-*.xml`).

- **Two section modes.** A section renders as an HTML table as soon as any of its cells, hidden ones included, has
  `colspan` greater than 1. Otherwise it renders as flexible section columns.
- **Table mode.** Hidden cells are taken out before placement, so the following cells of their row move left. The
  remaining cells are placed like an HTML table: `rowspan` blocks the slots below. Cells without a control keep
  their slot as blank space. The column count is the widest extent of the placed cells; the `columns` attribute of
  the section is ignored. Rows whose cells are all hidden disappear. When the section is narrow, cells stack row by
  row.
- **Column mode.** All cells, hidden ones included, are placed on the grid with `rowspan` blocking slots below. The
  column count is the highest number of cells in one row; the `columns` attribute is ignored (`"111"` gives three
  columns, `"12"` two equal ones). A cell pushed to a column at or beyond the count is not rendered at all. Each
  column then lists its visible cells with a control from top to bottom: hidden and empty cells take no space,
  spacers do. Rows do not line up across columns. When the section is narrow, columns stack one after another.
- **Stacking** starts below roughly 330 pixels per column (two columns stack at a 640 pixel section and not at
  680; three at 960 and not at 1160; four at 1160 and not at 1560).
- A hidden section is not rendered; header fields were not rendered for a new record.
- Tabs and sections may have no name (forms created by the system); they are only identified by their id.

## Decision

- **A layout model with a resolver.** `D365Tools.Solutions` reads FormXml into tabs, tab columns, sections, rows
  and cells (header and footer are sections of their own) and resolves each section with the rules above into a
  mode, a column count and, per cell, its rendered column and row, or the reason it is not shown (`hidden`,
  `dropped`, `empty`). All coordinates the tools show and take are these rendered ones (1-based), not XML grid
  positions. The probe forms are golden fixtures: the resolver must reproduce every measured position.
- **An ASCII map.** Each section is drawn as a grid of control names (`*` required column, `(ro)` read-only,
  `[subgrid]` and other kinds of unbound controls, `^` under a row span, table spans merged); controls that are not
  shown are listed below the grid. The map is part of `describe_form`, of every `update_form` preview (changed
  sections before and after) and of `dvt solution form`.
- **Three tools in the `customizing` toolset.** `list_forms` and `describe_form` read; `update_form` writes and is
  `DevOnly` with the existing preview, elicitation, confirmation token, rate limit and audit flow. `update_form`
  changes main, quick create and quick view forms that are customizable; other form types are refused.
- **Operations instead of raw XML.** `update_form` takes a list of operations applied in order: add a field,
  subgrid or spacer; move, remove or change a control (label, visibility, read-only, label shown, column and row
  span); add, change (label, flags, column count), move and remove sections; add, change, move and remove tabs.
  There is no raw FormXml write: the operations keep the document valid and the positions predictable.
- **Placement by intent, verified by the resolver.** A control goes `before` or `after` another control, which means
  directly above or below it in the same rendered column, or `at` a section position (column and row as
  `describe_form` reports them; without a row at the end of that column, without a column at the end of the
  section). The editor turns the intent into a grid change that respects the section mode: in column mode it uses a
  free slot or shifts only that column; in table mode it uses a free slot or inserts a row, because shifting one
  column would break the rows of the others. Hidden cells of a table travel with the visible cell they precede, so
  they do not change which cells share a row. After every placement the resolver runs again and the edit fails
  (`customizing.form.placementFailed`) unless the control renders exactly where it was asked to be. A span that
  would cover other cells is refused. Sections with cells the client drops cannot be edited until fixed, because
  any change would change what is shown.
- **Column count changes reflow in reading order.** Column mode fills the new columns top to bottom, table mode
  fills rows left to right; the declared `columns` attribute is updated as well.
- **Generated and derived values.** New cells and new unique ids are GUIDs. The control class comes from the column
  type and format (text, e-mail, URL, ticker, text area, whole number, duration, time zone, language, decimal,
  float, money, date, two options, choice, status reason, multi-select choice, lookup, customer, owner, party list,
  regarding); the class ids are the ones the form designer writes, read from the lab's system forms. Control ids are
  the column name, numbered when taken; spacers get `spacer_1`, `spacer_2` and so on, because the client renders a
  spacer with the bare id `spacer` without the attribute that tests use to find it. New tabs get one section per
  tab column.
- **Checks.** Columns must exist and be valid for forms (one `RetrieveMetadataChanges` call for type, format,
  required level, form flag and display names). A subgrid's view must belong to its table. Control ids, cell ids,
  section and tab names must stay unique. The last control of a required column (application or system required)
  is only removed with `allowRequired`, and the preview names it. Events, libraries and parameters of existing
  controls are not touched. Problems that remain (for example columns that no longer exist) are shown as warnings.
- **Labels.** Labels live inside FormXml. A plain text is written in the language of the form's first label (the
  base language the designer writes); an object sets texts per language code, checked against the provisioned
  languages; other languages keep their text. New fields default to the column's display names.
- **Solution membership and publishing.** The form is written with one `Update` of `formxml`, added to the solution
  with `AddSolutionComponent` (component type 60), and the table is published; the result points to
  `dvt solution export`.
- **Offline counterpart.** `dvt solution form <folder> --table <name> [--form <id or name>]` reads
  `Entities/<table>/FormXml/<type>/*.xml` of an unpacked solution, lists the forms with their problems (duplicates
  and dropped cells; there is no metadata offline) and fails when one has a problem, or prints the map of one form.
- **Visual verification.** The live smoke tests (`npm run test:live`, not part of `check:full`) change the main
  form of the lab table through the tools and, when `D365T_LIVE_BROWSER` is set, open it in Firefox through
  Playwright and assert, for every tab and section, that each control lies inside its section, that controls of one
  rendered column share their left edge and go down in row order, that columns go left to right, that table rows
  share their top edge, and that hidden controls are not rendered. Firefox cannot answer the server's NTLM
  challenge, so the test routes every request of the page through an `HttpClient` with managed NTLM;
  `D365T_LIVE_HOST_ADDRESS` optionally names the address of the host for labs without DNS. Screenshots, the page
  markup and the measured boxes go to `D365T_LIVE_SCREENSHOTS`. The original form is restored and published.
- **Web API client.** The tools use `Retrieve`, `RetrieveMultiple` and `Update` of `systemform`,
  `RetrieveMetadataChanges` (with the `Format` attribute property), `RetrieveProvisionedLanguages`,
  `AddSolutionComponent` and `PublishXml`, all already supported (ADR 0053, ADR 0055).
- **Texts.** Model and editor errors live in `D365Tools.Solutions` (`customizing.form.*`,
  `customizing.repository.form*`), tool errors in the MCP server (`mcp.customizing.form.*`).

## Consequences

- A preview costs two roundtrips (form, metadata), one more when a label names languages and one per subgrid view;
  a confirmed write adds the update, `AddSolutionComponent` and the publish. The preview reads the form again on
  confirmation, so a change made in between is part of what is written.
- Positions follow the rules measured on 9.1 at wide screens. Narrow screens stack sections as described; the
  tools show the wide layout and the stacking order follows from the mode.
- The legacy web client lays out the XML grid directly; positions there can differ for sections in column mode
  with hidden or empty cells.
- Publishing the table also publishes its other pending changes.
- Header and footer edits are supported, but their rendering is not verified in the browser.

## Revisit when

- Online Dataverse or a newer on-premises version renders sections differently (rerun the probe forms and the live
  test).
- Business process flows, form events and libraries, quick view form controls, web resources or iframes need to be
  added through the tools.
- Narrow layouts (phone, tablet) need their own positions.
