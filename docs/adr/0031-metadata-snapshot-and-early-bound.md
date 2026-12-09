# 31. Metadata snapshot format and early-bound C# output

- Status: Accepted
- Date: 2026-12-10

## Context

[ADR 0011](0011-early-bound-generator-and-snapshot.md) decided that early-bound code is generated from a
committed metadata snapshot. This record fixes the snapshot format and the shape of the generated C#. No
environment was available, so the format is designed from the public Dataverse metadata documentation and the
output from the public SDK types; it copies no other generator's output.

## Decision

**Snapshot** (`schemas/metadata-snapshot.schema.json`, format version 1)

- A folder with `tables/<logical name>.json`, `optionsets.json` (global choices) and `customapis.json`. Every
  file carries `formatVersion` and `kind`; the reader rejects unknown versions, unknown properties and files
  whose name and content disagree. Files are sorted and hold no timestamps or ids.
- A table file holds names, primary columns, ownership, labels per LCID, columns (type, required level, length,
  precision, date behaviour, lookup targets, choice reference or local options, create/update/read validity),
  alternate keys and the three relationship lists. Column types outside the supported list are left out by the
  snapshot writer; new types are added with a new format version.
- The reader validates names, duplicates, references and type-specific details and reports every problem with a
  stable diagnostic code before anything is generated.

**Configuration** (`earlyBound` in `d365tools.config.json`): snapshot folder, an explicit list of tables and of
custom APIs (there is no "generate everything"), the LCID used for names and comments, and per output the
folder, namespace, shared project file name and whether to emit the proxy types attribute.

**Generated C#** (C# 7.3, no reflection, compiles against both SDK flavours)

- Identifiers are schema names with the first letter upper-cased, so they are never keywords; clashes with
  inherited or generated members get a numeric suffix in a fixed order.
- One partial class per table deriving from `Entity`, with name constants, nested `Fields`, `LookupTargets`,
  `Relationships` and `Keys` classes, and a `ReferenceBy<Key>` helper per alternate key. `Id` and the primary
  key column stay in sync.
- Typed properties use `GetAttributeValue<T>` and `SetAttributeValue`. A column that is valid for neither create
  nor update has no setter.
- Choice columns have two properties: a nullable enum (a list for multi-select) and a `Raw` accessor with the
  SDK type. Option values that the enum does not define read as null (or are left out of the list) and stay
  available through the raw accessor. Each enum has a converter class that maps with a `switch`. Only the raw
  property carries the logical-name attribute.
- Enums: one per global choice in use, one per column with a local choice. Member names come from the labels.
- One request and response class per custom API with typed parameters; value-type results and optional
  parameters are nullable.
- A generated `.projitems` lists the files. It is imported into exactly one assembly per process (a plug-in
  assembly for net462, a model assembly for tools), which then carries the generated `ProxyTypesAssembly`
  attribute; the attribute can be switched off when the importing assembly declares it itself.

## Consequences

- Generation needs no credentials and is checked by golden files and by a contract test project that compiles
  the output for net462 and net11.0 and runs behaviour tests on net11.0.
- Names follow the schema names, not .NET naming conventions; that keeps them recognisable and stable.
- Read-only columns can only be filled through the attribute collection, which is what test fakes do.

## Revisit when

- A command that writes the snapshot from an environment exists: check the format against real metadata.
- Typed navigation properties, a typed service context or the TypeScript output are added.
- The data contract namespace of custom API messages or the file column mapping (`Guid`) proves wrong against a
  real environment.
