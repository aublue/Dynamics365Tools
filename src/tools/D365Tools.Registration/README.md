# D365Tools.Registration

Reads the registration attributes of a compiled plug-in assembly and writes the registration manifest
(`schemas/plugin-registration.schema.json`). License: AGPL-3.0-only. Target framework: `net11.0`. Used by
`dvt plugin manifest`; the decisions are in ADR 0041.

- `PluginManifestReader.Read(path)` loads the assembly into a `MetadataLoadContext` (no plug-in code runs) and builds
  the manifest. Errors are `D365Exception`s with `registration.*` keys; the English texts are in `i18n/en.json`.
- `ManifestJson.Serialize(manifest)` gives the deterministic file content; `ManifestJson.AreEqual` compares it with a
  committed file.
- `DeterministicId` derives the version 5 UUIDs that make registering the same manifest again idempotent.

Registering a manifest in Dataverse is not part of this library yet.
