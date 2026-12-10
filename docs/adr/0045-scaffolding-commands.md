# 45. Scaffolding commands: `dvt new`

- Status: Accepted
- Date: 2026-12-10

## Context

New plug-ins, custom APIs, form scripts, translation keys and PCF controls should start from the reference
implementations of the project template and not from a blank file or a copy that drifts. The commands must be safe to
run in a project with uncommitted work, deterministic, and they must not weaken the rules the template enforces
(early-bound types, keyed texts, one entry per form, registration by attribute).

## Decision

- **Library and command.** `D365Tools.Scaffolding` (AGPL, `src/tools`) plans the files; `dvt new plugin|custom-api|
form-script|i18n-key|pcf` in `D365Tools.Cli` runs it. A scaffolder returns a `ScaffoldPlan` (create or edit, path,
  full content). Nothing is written while planning, so `--dry-run` prints exactly what a real run does, and a failing
  plan leaves no partial result.
- **Project root.** The folder with `d365tools.config.json`, found upwards from the current directory, or `--root`.
  The layout of the template (`backend/Plugins`, `backend/Plugins.Tests`, `frontend/forms/<table>`, `frontend/test`,
  `i18n`, `pcf`) is fixed; namespaces come from the `RootNamespace` of the two projects and the early-bound namespace
  of the configuration.
- **Never overwrite.** A file to create that exists is the error `scaffold.file.exists`. Editing is limited to the
  form entry and the i18n files.
- **Names.** Plug-in, script, form and control names are PascalCase, tables are logical names, custom APIs need a
  publisher prefix (2 to 8 lower-case characters, underscore). Violations are usage errors (exit code 2); other keyed
  errors exit with 1.
- **Early-bound first.** The table of a plug-in must be in `earlyBound.tables`, and a custom API must be in
  `earlyBound.customApis` and in the snapshot; the class uses the generated types and takes the parameters from the
  snapshot, so declaration and generated request class cannot disagree. Messages: Create, Update, Upsert (row target),
  Assign, Delete, SetState (reference target). Asynchronous steps need PostOperation (rule D365T007).
- **Form scripts.** The script, a test and the registration in `<Form>.entry.ts`. The entry is edited only at two
  marker comments, `// dvt:imports` and `// dvt:scripts`: the import and the list entry are inserted above them with
  their indentation. If a marker is missing the command fails (`scaffold.form.entryMarkerMissing`) and changes
  nothing. A missing entry is created with both markers. The generated form type must exist.
- **Translation keys.** `dvt new i18n-key <key> --en .. --de ..` inserts into every configured language file; a text
  is required for each configured language. The key format is the rule of the generators (`KeyFormat`, shared with
  `KeyFormatRule`), placeholders must equal those of the default language. New entries go before the first sibling
  that sorts after them (ordinal), so sorted files stay sorted; files are rewritten with two-space indentation, LF and
  a final line end.
- **PCF.** A control folder with manifest, entry point, service, tokens, TypeScript messages, resx labels, manifest
  types and a test, shaped like the reference control.
- **Templates** are embedded resources with `%%Token%%` placeholders, derived from the reference files. Tests keep
  them honest: golden files for the rendered output, a Roslyn compilation of every plug-in variant against the
  assemblies of the template's own test project, and `tsc --noEmit` with the template's frontend and PCF
  configurations on a copy of the template with the scaffolds applied. Template resources must not be named `*.cs.*`
  (MSBuild treats `cs` as a culture and moves them into a satellite assembly).

## Consequences

- Reference files that scaffolds depend on (the entry markers, the generated form types, the project files) are part
  of the contract; the tests fail when they drift.
- Scaffolded test classes only check the registered step; business tests are written by the developer.
- A custom API must exist in the snapshot before it can be scaffolded; adding it to Dataverse and the snapshot stays a
  separate step.

## Deferred

- Images, filtering attributes and further messages for `new plugin`; custom API creation in the snapshot.
- Vitest runs of the scaffolded TypeScript in the test suite (only type checking runs there).
