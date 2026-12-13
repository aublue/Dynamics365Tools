<!-- SPDX-License-Identifier: MIT -->

# Frontend: form scripts, web resources and validation

Area rules for `frontend/`. The project rules in `../AGENTS.md` apply first.

## Commands

```bash
npm run gen                                  # regenerate frontend/generated/earlybound after metadata changes
npm run typecheck --workspace frontend
npm test --workspace frontend                # Vitest with the 90 % coverage gate
npm run build --workspace frontend           # production bundles, size budgets
npm run build:dev --workspace frontend       # readable bundles with source maps, for debugging only
dotnet tool run dvt -- new form-script <table> <Form> <Name> --dry-run
dotnet tool run dvt -- push web --webresources frontend/dist/Main/WebResources --dry-run
```

## Form scripts

- **One entry per form:** `forms/<table>/<Form>.entry.ts` with `createFormEntry`. Only its `onLoad` is registered in
  the form editor. The entry holds no logic, only the list of scripts and services. `dvt new form-script` inserts at
  the `// dvt:imports` and `// dvt:scripts` markers; keep them.
- **Small scripts with one job each** (`*.script.ts`), typed with the generated form type (`AccountMainForm`). A script
  implements the form-runtime interfaces (`IOnChange`, ...) and declares its handlers in the handler lists with
  `on([Account.Fields.CreditLimit], this.limit)`: named methods, no anonymous logic, so each handler is testable.
- **Handlers are registered by the loader only.** Never call `addOnChange`, `addOnSave`, `addPreSearch` yourself.
- **Dependencies by injection only:** `static readonly inject = [...] as const` with tokens, no decorators, no
  `reflect-metadata`. Scripts never create their dependencies and never touch the global `Xrm`.
- **Order** only through constructor injection or `runsAfter`; never flags, globals, `setTimeout` or event tricks.
- Logging through the injected `ILogger`, never `console`.
- Client API best practices: `formContext` from the execution context, no `Xrm.Page`, no synchronous requests, no DOM
  access to the form, asynchronous `OnLoad`/`OnSave` used correctly.
- Dataverse calls only through the typed Web API client (`@d365tools/webapi`), with explicit columns.
- Texts through generated catalog entries; errors as keys. No literals users can see.

## Validation (shared with plug-ins)

- Rules live in `validation/*.rules.ts` and are listed in `validation/validation.rules.entry.ts`. The same rules run
  in the form (`createValidationScript`) and, as the bundle `dist/validation/validation-rules.js`, in plug-ins through
  the Jint-based validation runtime. Never duplicate a rule in C# or in a form script.
- Rules are pure and synchronous: no clock, random, `Intl`, locale functions, globals, network, `async`, `this`. Regular
  expressions only with the `i` and `m` flags, no lookbehind, no Unicode property escapes. `validationRulesLintConfig()` of `@d365tools/validation` enforces this in ESLint.
- Rules return failures with a key, values and the column, never text.
- Every rule gets test vectors in `test/vectors/` that run against the sources and the built bundle; plug-ins that
  validate run the same vectors in their tests.

## Build

- webpack only; entries are found automatically. Do not add forms to `webpack.config.ts`, no hashes in file names, no
  dynamic chunks, no source maps in production bundles.
- Budgets: 40 KB minified per form entry, 16 KB for the validation bundle. Keep within them; do not raise them.

## Tests

Vitest with `@d365tools/xrm-fake` (`createFormContext`) and Vitest mocks. No other test or mocking frameworks. Test
each script through its handlers and the whole form through its entry, as `test/account-form.test.ts` does.
