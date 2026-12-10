# 38. Solution source normalization, versioning, pack mapping and zip reproducibility

- Status: Accepted (preliminary: verified only on self-made fixtures)
- Date: 2026-12-10

## Context

Unpacked solution source must produce small, meaningful diffs, built binaries (plug-in assemblies, web resources) must not live in solution source, and packs must be reproducible. `pac` 2.16.1 on Linux unpacks fine but writes inconsistent encodings (BOM on the manifest files, verbatim server bytes for component `.data.xml`), stamps the current time into every zip entry, and `pac solution version` crashes (spike S5).

## Decision

All four tools live in `src/tools/D365Tools.Solutions` and are exposed as `dvt solution ...`. They are text-level tools: no XML is re-serialized, so `<a></a>` stays `<a></a>`.

- **Normalization (`normalize <folder> [--check]`)** applies to every `*.xml` file: UTF-8 with BOM (matches pac's manifest files; the one-time BOM on `.data.xml` files is harmless and stays through pack and unpack, tested with pac), LF, no whitespace after the last markup, attributes sorted by name inside each tag (namespace declarations first; XML attribute order carries no meaning), and `RootComponent` entries sorted by type, then schema name or id (a set). Element sequences are never reordered, because order matters in places such as form XML cells. Files that are not valid UTF-8 XML, use another encoding, or carry a DTD are an error. The result is idempotent. `--check` lists files that would change and exits with 1.
- **Volatile values are not stripped.** `IntroducedVersion`, `SolutionPackageVersion`, `generatedBy` and similar values are read by the import; without real exports we cannot name a value that is safe to drop. Revisit with real exports.
- **Version (`version <folder> --set x.y.z.w | --bump major|minor|build|revision`)** edits only `SolutionManifest/Version` in `Other/Solution.xml` as text. Bumping resets the lower parts. Versions are four non-negative integers. The pipeline remains the only normal producer of release versions.
- **Mapping (`mapping`)** writes the `pac solution pack --map` file with one `FileToFile` directive per plug-in assembly (`PluginAssemblies/<folder>/<name>.dll`, folder found in the solution source from the `.dll` or `.dll.data.xml`) and per web resource (`WebResources/<name>`), plug-ins first, each group ordered ordinally. `FileToPath` is not used: with pac 2.16.1 it only matches flat folders, and explicit entries are checkable. `to` is relative to the solution folder (verified: pac resolves relative targets against `--folder`, not the mapping file, and accepts only forward slashes). A web resource must exist in the solution source (as `.data.xml` or file); the built file must exist.
- **Registration summary:** web resources come from `registration-summary.json` of the web resource build, exactly `{ "version": 1, "forms": [ { "webResourceName", ... } ] }`; any other version is a keyed error. The built file is `<dist folder>/<webResourceName>`, the path webpack emits.
- **Zip reproducibility (`normalize-zip <zip> [--check]`)** rewrites entry times to 1980-01-01, orders entries (ordinal by name, `[Content_Types].xml` last, as pac writes it) and fixes the entry attributes; content is untouched. Output is stable for one .NET runtime. An opt-in test (`D365TOOLS_PAC_TESTS=1`) packs twice with pac and compares hashes after normalization.

## Consequences

- The first normalization of an existing solution produces a large one-time diff.
- Sorting attributes and `RootComponent` entries changes pac's raw output order; later exports are normalized again.
- Entries other than `[Content_Types].xml` are sorted; pac's own order is not guaranteed to match, and import of such zips is not verified against a real environment.
- Mapping paths are only correct relative to the `--folder` used for packing.

## Revisit when

- A real export shows volatile values, or other order-free sequences worth sorting.
- The summary format gets a new version.
- Import of a normalized zip into a real environment shows a problem.
