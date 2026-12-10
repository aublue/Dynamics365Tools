# @d365tools/validation

Validation rules written once in TypeScript. They run in form scripts and, from the same source, in
plug-ins through Jint (`D365Tools.Runtime.Validation`).

License: MIT. Design: ADR 0042.

## Rules

A rule is a pure function over a plain record snapshot that returns failures
`{ key, args, field? }`. Rules never produce text; keys are translated where the failure is shown.

```ts
// account.rules.ts
export const AccountTable = defineTable("account", {
  name: "string",
  creditlimit: "number",
  revenue: "number",
  numberofemployees: "number",
});

export const accountRules = ruleSet(AccountTable, [
  required("name"),
  maxLength("name", 160),
  range("creditlimit", { min: 0, max: 50_000 }),
  when((account) => (account.revenue ?? 0) >= 1_000_000, required("numberofemployees")),
  crossField({ fields: ["creditlimit", "revenue"], test: ..., message: myEntry, args: ... }),
]);
```

Combinators: `required`, `maxLength`, `range` (keys `validation.range`, `.min`, `.max`), `pattern`
(flags `i` and `m` only), `when`, `crossField`, `all`. Every combinator takes `{ message }` to report
a project key instead of the built-in one. `null`, absent values, blank texts and empty lists count
as missing; the other rules pass missing values.

Rule files (`*.rules.ts`, `*.rules.entry.ts`) must stay deterministic and Jint-compatible. Add the
lint configuration:

```ts
import { validationRulesLintConfig } from "@d365tools/validation/eslint";
export default [...others, validationRulesLintConfig()];
```

## Form

```ts
createFormEntry<AccountMainForm>({
  scripts: [createValidationScript<AccountMainForm>(accountRules)],
  translations: [...validationMessages, ...projectTexts],
});
```

On change the changed column is validated and its notification shown or cleared. On save every
failing column gets a notification and the save is cancelled with the first failure.

## Plug-ins

A rules entry exports `validate` from `createJsonEntry(createValidator([accountRules, ...]))`. Build
it with `createValidationBundleConfig` (`@d365tools/webresource-build`) into `validation-rules.js`,
embed the file into the plug-in assembly and validate with `RecordValidator` (see the .NET
library's README). The JSON contract is `{ version: 1, table, known, failures }`.

## Parity tests

`@d365tools/validation/testing` runs the shared vectors in `tests/validation-vectors/`; the .NET
tests run the same files through Jint.
