# 30. i18n generator

- Status: Accepted
- Date: 2026-12-10

## Context

Texts live in one hierarchical JSON file per language. The generator turns them into C# and TypeScript code
that the two i18n runtimes (see ADR 29) consume directly. The key format, the generated shapes, the
configuration location and the diagnostics need to be fixed, because generated names, the tests and the
runtimes all depend on them.

## Decision

- **Key format:** a key has at least two dot-separated segments. Each segment is lower camelCase (a lower-case
  ASCII letter, then ASCII letters or digits). A segment must not repeat its direct parent, because C# nests
  one class per segment. The first segment, in PascalCase, must not equal the name of the generated C# keys
  class (compiler error CS0542). Keys starting with `public.` are a stable contract and are exempt from the
  unused-key check.
- **TypeScript shape:** the module imports from `@d365tools/i18n` and exports one constant per key, named by
  joining the segments with `_`. Each constant is `defineEntry<Params>(translationKey("a.b"), { en, de })`
  with `/* @__PURE__ */` annotations, so a bundle that imports single entries contains only those. The type
  argument lists the placeholder names; `translate(translator, entry, params)` and `translateIn` of the runtime
  check them at compile time. The module also exports `allEntries` for `createCatalog`, plus `languages` and
  `defaultLanguage`. Unused exports, including `allEntries`, are dropped by the bundler.
- **C# shape:** a keys class with one nested static class per segment and a `TranslationKey` field per key,
  and a catalog class whose `Instance` is an `InMemoryTranslationCatalog` holding every text.
- **Configuration:** `d365tools.config.json` lives only in the repository root (the directory the tool is
  started in, or `--root`). `--config` may be given more than once to run several configuration files; all
  paths in a file are relative to that file and must stay inside its directory.
- **Output ownership:** each module owns its output directory and deletes files there only when they carry the
  generated-file header. Generated files are never scanned as references, so an output folder of `.` works.
  Two modules writing the same path is an error.
- **Resource files** are UTF-8; a byte order mark is accepted.
- **Diagnostics** are stable codes, all errors; generation stops and writes nothing:
  `generator.config.invalid`, `generator.config.notFound`, `generator.i18n.fileMissing`,
  `generator.i18n.invalidJson`, `generator.i18n.invalidValue`, `generator.i18n.invalidKey`,
  `generator.i18n.duplicateKey`, `generator.i18n.keyConflict`, `generator.i18n.missingTranslation`,
  `generator.i18n.placeholderMismatch`, `generator.i18n.unusedKey`, `generator.output.pathConflict`.

## Consequences

- The generated TypeScript depends on the runtime package; generated C# depends on the .NET runtime.
- Key names are restricted, which keeps generated identifiers valid in both languages.
- Adding a diagnostic code or changing the generated shape is a visible, reviewable change (golden files).

## Revisit when

- A third output language is needed, or keys must contain characters outside the camelCase format.
