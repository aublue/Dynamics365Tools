# Validation vectors

Shared test cases for the unified validation (ADR 0042). The TypeScript rules (Vitest) and the .NET
host with Jint (MSTest) run every file here and must give the same results.

| File          | Rules                                                                       |
| ------------- | --------------------------------------------------------------------------- |
| `vector.json` | `src/runtime/ts/validation/test/vectors/vector.rules.ts` (every combinator) |

The vectors of the project template's account rules (`account.json` and `generated/account-rules.js`) live in
`templates/dataverse-project/frontend/test/vectors/`, so they ship with the template package (ADR 0051). The .NET
tests run them together with the files here.

## Format

```jsonc
{
  "description": "…",
  "bundle": "vector-rules.js", // committed bundle in generated/
  "table": "acme_vector", // default table of the cases
  "catalog": { "en": { "vector": { "amountTooHigh": "…" } }, "de": { … } }, // project texts
  "cases": [
    {
      "description": "…",
      "table": "other", // optional
      "record": { "title": "x" }, // snapshot: strings, numbers, booleans, lists, { id, logicalName }
      "known": false, // optional, default true
      "expected": [{ "key": "validation.required", "args": {}, "field": "code" }],
    },
  ],
  "messages": [{ "key": "validation.maxLength", "args": { "max": 3 }, "en": "…", "de": "…" }],
}
```

`expected` is compared exactly and in order. `messages` must cover every key the rules use, in every
language.

## Bundles

`generated/*.js` are the built rule bundles that the .NET tests embed. They are written by the Vitest
file snapshots; when rules change, run the tests with `-u` and commit the new bundles. Do not edit
them by hand.
