# PCF controls of the project template

One folder per control. `CharacterCounter` is the reference: a text input that shows how many characters
are left.

```
CharacterCounter/
  ControlManifest.Input.xml   manifest (version is bumped by the pipeline, not by hand)
  generated/ManifestTypes.d.ts  IInputs / IOutputs, hand-written to the shape `pac pcf` generates
  strings/*.resx              labels the manifest references (maker portal only)
  index.ts                    entry point: wires dependencies, no logic
  counter-presenter.ts        control logic; talks to the service, the view and `notifyOutputChanged`
  counter-service.ts          counting and wording, no DOM
  counter-view.ts             DOM behind `ICounterView`
  messages.ts                 texts users see (TypeScript i18n)
```

## Decisions

- **Texts** use the repo's TypeScript i18n (`defineEntry`, typed placeholders, build-time, tree-shaken),
  like form scripts. The language comes from `context.userSettings.languageId`. The resx files only hold
  the labels the manifest references.
- **Types:** `ManifestTypes.d.ts` is written by hand because generating it needs `pac`. A test compares it
  with the manifest. Replace it with the real output when you use `pac pcf`; no code changes.
- **Build:** `npm run build` uses `createPcfConfig` of `@d365tools/webresource-build` (webpack and
  `ts-loader`), not `pcf-scripts`: its license is custom and it pulls heavy dependencies. Controls are
  found by their manifest; the output is `dist/<Control>/bundle.js`. Packaging into a solution is not
  part of this template yet.
- **No `context.webAPI` in logic.** If a control needs Dataverse data, register `context.webAPI` as
  `WebApiTokens.Transport` of `@d365tools/webapi` in the entry point and inject the client.
- **Tests** use `@d365tools/pcf-fake` (`renderControl`, `inputsFor`) and happy-dom for the DOM.
- **Design:** no own colors or fonts; the platform theme applies. For Fluent UI components use a
  virtual (React) control later.

## Adding a control

Copy the folder, rename it, change `namespace`, `constructor` and the property list in the manifest,
and update `generated/ManifestTypes.d.ts` to match. Add its texts in `messages.ts` in every language.
