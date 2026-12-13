<!-- SPDX-License-Identifier: MIT -->

# PCF code components

Area rules for `pcf/`. The project rules in `../AGENTS.md` apply first; `README.md` here explains the reference
control `CharacterCounter/` and the build.

## Commands

```bash
dotnet tool run dvt -- new pcf <Namespace> <Name> --dry-run
npm run typecheck --workspace pcf
npm test --workspace pcf                     # Vitest with the 90 % coverage gate
npm run build --workspace pcf                # dist/<Control>/bundle.js
```

## Rules

- The control class (`index.ts`) is only the entry point: it wires dependencies. Logic lives in injected services and
  presenters, never in `init` or `updateView`.
- No `context.webAPI` or `Xrm` in logic. Register the platform API as the transport of `@d365tools/webapi` in the entry
  point and inject the typed client.
- Keep `ControlManifest.Input.xml`, `<Control>/generated/ManifestTypes.d.ts` and the property list in sync; a test compares
  them. The control version is raised by the pipeline, not by hand.
- Texts users see go into `messages.ts` in every language; the `.resx` files only hold the labels the manifest
  references. The language comes from `context.userSettings.languageId`.
- No own colors or fonts: the platform theme applies. Use platform libraries and only declared features.
- Tests use `@d365tools/pcf-fake` (`renderControl`, `inputsFor`) and happy-dom; cover every branch.
