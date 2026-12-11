# 54. MCP customizing tools: ribbon, labels and external values

- Status: Accepted
- Date: 2026-12-11

## Context

Developers want an agent to change a table's ribbon, the translated labels of a column and its options, and the
external values of choice options, without the classic designer tools. These are customizations: they must only
happen in the developer's own unmanaged solution on Dev, and must end up in the repository. Dataverse 9.1 (the
on-premises target of ADR 0053) has no message for external values (`UpdateOptionValue` rejects the parameter and
metadata `PUT` ignores it silently), and `UpdateAttribute` with `MergeLabels` still overwrote languages that were
left out when tried against 9.1.

## Decision

- **New toolset `customizing`** with `describe_labels` and `ribbon_export` (read) and `ribbon_import`, `set_labels`
  and `set_external_values` (write). Write tools are `DevOnly`: offered only for profiles of type `dev` with
  `--allow-write`, and checked again on every call. They use the existing preview, elicitation and confirmation
  token flow, the rate limiter and the write audit.
- **Repo-first.** Tools change Dev and publish; they never write the repository. The result names what was published
  and points to `dvt solution export`, which brings the change into the repository. `dvt solution ribbon` reads and
  writes a table's `RibbonDiff.xml` in an unpacked solution folder offline, with the same checks.
- **Ribbon and external values by a minimal solution import.** The tool publishes the target (so pending changes
  are not lost), exports the given unmanaged solution, and imports it again under the same unique name with only
  the target: for the ribbon the table shell (name, entity info without columns, the new `RibbonDiffXml`); for
  external values the single column or global choice with the changed `ExternalValue` attributes. Other parts,
  other root components and missing dependencies are removed; the import overwrites unmanaged customizations, does
  not publish workflows, and is followed by a publish. Checked against 9.1: columns, forms and views of the table
  stay unchanged, and importing an earlier ribbon removes what was added. The table or choice must be in the
  solution (`customizing.solution.componentMissing`).
- **Ribbon checks before the preview.** Well-formed XML without DTD, root and required sections, unique ids, defined
  `$LocLabels`, commands and rules defined in the diff or in the table's merged ribbon (`RetrieveEntityRibbon`), and
  every `$webresource:` existing. The given XML replaces the whole ribbon of the table.
- **Labels with full sets.** `set_labels` validates language codes against the provisioned languages, then sends
  the current labels overlaid with the new ones and `MergeLabels`, so other languages keep their text. Column labels
  go through `UpdateAttribute`; on the Web API the handler reads the definition and replaces only display name and
  description, so no other property is changed by accident. Option labels go through `UpdateOptionValue`, to the
  global choice when the column uses one. `solution` is optional and adds `SolutionUniqueName`.
- **Web API client.** `RetrieveAttribute`, `UpdateAttribute`, `UpdateOptionValue`, `RetrieveProvisionedLanguages`
  and `RetrieveEntityRibbon` join the supported requests of ADR 0053, with request headers on single operations.
  The MCP reader may send only an allow-list of read requests through its generic execute path.
- **Texts.** New errors live in `D365Tools.Solutions` (`customizing.*`) and the MCP server (`mcp.customizing.*`),
  English only as all tool texts (ADR 0015).

## Consequences

- External values and ribbons work on 9.1 and online alike, at the cost of an export and an import per change
  (seconds to a minute for a large solution) and a publish of the table or choice, including other pending
  unpublished changes of it.
- `set_labels` with option changes reads the column twice in the preview; label writes cost one call per column or
  option plus one publish.
- A ribbon larger than the response budget cannot be exported through MCP; use `dvt solution export` and
  `dvt solution ribbon`.

## Revisit when

- A Dataverse version accepts `ExternalValue` on `UpdateOptionValue` or `InsertOptionValue`, or `MergeLabels`
  keeps missing languages reliably.
- Customizing tools are needed outside Dev, or for components other than ribbons, labels and external values.
