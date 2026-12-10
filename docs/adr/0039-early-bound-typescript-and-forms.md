# 39. Early-bound TypeScript and form definitions

- Status: Accepted
- Date: 2026-12-10

## Context

[ADR 0031](0031-metadata-snapshot-and-early-bound.md) fixed the metadata snapshot and the C# output and left
the TypeScript output open. Form scripts need typed names for columns, choices, tabs and controls, and the form
runtime ([ADR 0018](0018-form-script-runtime.md)) needs one form type per form. Web API code needs entity set
and navigation property names. Forms were not part of the snapshot. As before, no environment was available:
the format follows the public Dataverse documentation and the public `@types/xrm` declarations.

## Decision

**Snapshot format version 2**

- Table files may carry `forms` and, on each relationship, `navigationProperty`. Both are optional. Version 1
  files stay valid, and the reader reads versions 1 and 2. A version 1 file that uses forms or navigation
  properties is rejected, so an older generator never sees them silently.
- A form has its id (a lower-case GUID; form ids are stable solution component ids), its name, its type (`main`
  or `quickCreate`), optional header controls and tabs with sections and controls. A control has the name that
  `getControl` takes and either the column it is bound to or the kind of an unbound control (`subgrid`,
  `webResource`, `iframe`, `quickView`, `other`).
- Without `navigationProperty` the generator uses the lookup column for many-to-one relationships and the schema
  name otherwise, which is what Dataverse uses unless someone renamed it.

**Configuration**: `earlyBound.typescript.output` switches the TypeScript output on. It uses the tables and the
label language of the `earlyBound` section. Every form of a configured table is generated.

**Generated TypeScript** (one module per file, plus `index.ts` re-exporting all of them)

- Names are the C# names, so both sides of a project read alike.
- Choices are `as const` objects with a union type of the same name; no TypeScript `enum`, so the output is
  erasable syntax and tree-shakes.
- Per table an `as const` object with the logical name, entity set name, primary columns, `Fields` (logical
  names) and `NavigationProperties`; an interface that maps each column to its `Xrm.Attributes` type (choice
  attributes carry their union type); and a row interface with the property names and JSON types of the Web API
  (lookups as `_<column>_value`, dates and ids as strings, multi-select choices as the comma-separated string).
- Per form an `as const` object with the form id and the names of tabs, sections and controls, and an interface
  of the same name for the form runtime: the unions of columns, controls, lookup controls, tabs and subgrids,
  and a typed form context whose `getAttribute` and `getControl` accept only names on the form and return the
  matching attribute or control type.
- A form is named after its table, its name and its type (`AccountMainForm`, `AccountQuickCreateForm`); a
  leading table name or a trailing type name in the form name is not repeated. Clashes get a numeric suffix.

**Form runtime**: a form type may declare `formContext`; `TypedFormContext` then uses it instead of the plain
platform form context. Form types without it behave as before.

**Template**: the project template has a snapshot under `metadata/` and a `d365tools.config.json`; the
hand-written form type is replaced by the generated one. `npm run gen` and `gen:check` run the template
configuration, and the check pipelines run `gen:check`.

## Consequences

- Form scripts use `Account.Fields.Name` and the form constants instead of strings, which the lint rule against
  string attribute access requires; names not on the form do not compile.
- `getAttribute` returns `null` for a name on the form, as the platform does when the form changed after the
  snapshot was taken.
- The root typecheck compiles a fixture against the expected output with positive and rejected usages.

## Revisit when

- A command that writes the snapshot from an environment exists: check the form format against real form XML.
- The Web API client needs more than names (formatted values, lookup annotations, typed `$expand`).
- Footer controls, business process flow controls or typed `ui.tabs` access are needed.
