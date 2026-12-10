# D365Tools.Solutions

Offline tools for unpacked Dataverse solution source and solution zips. License: AGPL-3.0-only. Target framework: `net11.0`. The commands are part of `dvt` (`dvt solution ...`, see `D365Tools.Cli`).

> **Preliminary: verified only on self-made fixtures.** The rules were developed against a minimal solution unpacked by pac 2.16.1 and hand-made variants. No real, large export (entities, forms, workflows, plug-in assemblies) has been used yet. Treat results on real exports with care and review the first normalization diff.

## Commands

```text
dvt solution normalize <folder> [--check]
dvt solution version <folder> (--set x.y.z.w | --bump major|minor|build|revision)
dvt solution mapping <out-file> --solution-folder <folder> [--plugin-assembly <name>=<path>]... [--webresources <dist folder>]
dvt solution normalize-zip <zip> [--check]
```

`--check` writes nothing, lists the files that would change and exits with 1. With `--json` each command writes one JSON line.

## Normalization rules (`normalize`)

Applied to every `*.xml` file below the folder; other files are never touched.

1. UTF-8 with byte order mark (what pac writes for the manifest files). Other encodings are an error.
2. LF line endings.
3. No whitespace after the last markup (pac writes none after `</ImportExportXml>`).
4. Attributes inside a tag are sorted by name (ordinal); namespace declarations stay first. Tags that are already sorted keep their exact text.
5. The `RootComponent` entries of `RootComponents` are sorted by type (number), then schema name or id. Skipped when the block holds anything but empty `RootComponent` elements.

Nothing else changes: no values, no other element order (form XML cells and similar sequences keep their order), no change of `<a></a>` to `<a />`, no stripping of `introducedversion`, `<Version>` or `solutionpackageversion`. The command is idempotent.

## Version (`version`)

Edits only the `<Version>` element directly below `SolutionManifest` in `Other/Solution.xml`, as text, and keeps BOM and line endings. It replaces the crashing `pac solution version`.

## Pack mapping (`mapping`)

Writes the file for `pac solution pack --map`, so built binaries stay out of the solution source: one `FileToFile` directive per plug-in assembly and web resource, plug-ins first, each group ordered by name. Targets are written relative to the solution folder, which is how pac 2.16.1 resolves them (checked on Linux; forward slashes only). Web resources are read from `registration-summary.json` in the build output folder (version 1: `{ "version": 1, "forms": [ { "webResourceName": ... } ] }`; the built file is `<folder>/<webResourceName>`; other versions are an error).

## Zip reproducibility (`normalize-zip`)

Rewrites all entry times to 1980-01-01 00:00, orders the entries (ordinal by name, `[Content_Types].xml` last as pac writes it) and fixes the entry attributes. Entry content is unchanged.

## Tests

The opt-in tests in `PacIntegrationTests` use the real pac. They run only with `D365TOOLS_PAC_TESTS=1` after `dotnet tool restore` in `spikes/s5-pac-linux`.
