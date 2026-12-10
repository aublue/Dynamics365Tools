# 43. PCF test fake, reference control and PCF-free Web API client

- Status: Accepted
- Date: 2026-12-10

## Context

PCF controls need the same test and build support as form scripts: a fake of the platform context, a
reference control to copy, and a build. The typed Web API client (ADR 0040) must also work in a control,
but it depended on `@d365tools/form-runtime`, which is form-script specific.

## Decision

- **Fake.** `@d365tools/pcf-fake` (MIT) fakes `ComponentFramework.Context<TInputs>` from the public type
  definitions (`@types/powerapps-component-framework`). Parts: parameters (typed builders per property
  type, minimal data set), `mode`, `userSettings`, `resources` (resx-like map and a small resx reader),
  `formatting` (subset on `Intl`), `utils`, `navigation`, `factory.requestRender` and `webAPI`. The Web
  API reuses the in-memory store of `@d365tools/xrm-fake`. Members that are not implemented throw, so a
  test never passes by accident. `renderControl` runs `init`, then `updateView`, and simulates input
  changes, resize, mode changes, the `notifyOutputChanged` to `getOutputs` round trip, and `destroy`.
  Builders are typed by the control's `IInputs`: a text value for a number input does not compile.
- **Web API decoupling.** The logger token moves to `@d365tools/logging` (`LoggerToken`); form-runtime's
  `Tokens.Logger` is the same token object, so nothing changes for form scripts. The Web API client no
  longer imports form-runtime. Its default transport is the global `Xrm.WebApi`, read lazily on every
  call; a PCF control registers `context.webAPI` as `WebApiTokens.Transport`. This replaces the
  "depends on form-runtime" consequence of ADR 0040. The only behaviour change: a form script that
  overrode `Tokens.WebApi` in its container now registers `WebApiTokens.Transport` instead.
- **Build.** The standard `pcf-scripts` package is not used: its license is a custom one ("SEE LICENSE IN
  LICENSE"), and it pulls babel, sass, application insights and about 200 MB of dependencies (see the pac
  spike). `createPcfConfig` in `@d365tools/webresource-build` builds every folder that has a
  `ControlManifest.Input.xml` into `dist/<Control>/bundle.js` with the webpack and `ts-loader` setup the
  form scripts already use. The bundle ends with a small block that registers the class: if `ComponentFramework.registerControl`
  exists it is called with `<namespace>.<constructor>` and the class, otherwise the class is stored at
  that path on the global object (namespace objects created as needed). This contract was read from the
  webpack setup of the published `pcf-scripts` 1.51.1 (`webpackConfig.js`, function `generateStub`;
  read only, not a dependency, nothing copied). It has not been run against a real environment; verify
  it when the first control is imported into Dev.
- **Types.** `generated/ManifestTypes.d.ts` (`IInputs`, `IOutputs`) is hand-written to the shape `pac pcf`
  generates, with a test that it matches the manifest. It can be replaced by real tool output.
- **Texts.** Texts a control shows to users use the repo's TypeScript i18n (typed entries, tree-shaken,
  build-time), the same as form scripts, with the language taken from `context.userSettings.languageId`.
  resx files stay only for the labels the manifest references (`display-name-key`), because the platform
  requires them there. `context.resources.getString` is not used at run time.
- **Reference control.** `templates/dataverse-project/pcf/CharacterCounter`: the class only wires; logic
  is in injected services (counting and wording, presenter, view behind an interface).

## Consequences

- PCF consumers need `@d365tools/webapi`, `@d365tools/di`, `@d365tools/i18n`, `@d365tools/logging`; not
  form-runtime.
- The fake covers a subset. Adding a capability means extending the fake with tests.
- `updatedProperties` values the harness reports (`parameters`, `layout`, `mode`) are the fake's
  convention for the cases it simulates.

## Revisit when

- A control is imported into a real environment (confirm the registration call).
- React (virtual) controls or the data set paging need testing.
