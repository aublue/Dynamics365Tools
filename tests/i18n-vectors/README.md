# i18n test vectors

Shared test cases for the translation runtime. The .NET and TypeScript implementations must both pass every
case in every `*.json` file of this directory.

## File format

```json
{
  "description": "What the file covers.",
  "catalog": {
    "en": { "greeting": { "hello": "Hello {name}!" } },
    "de": { "greeting": { "hello": "Hallo {name}!" } }
  },
  "cases": [
    {
      "description": "What the case checks.",
      "language": "de-AT",
      "key": "greeting.hello",
      "params": { "name": "Ada" },
      "expected": "Hallo Ada!"
    }
  ]
}
```

- `catalog`: one hierarchical object per language, in the same shape as the i18n resource files. Keys are the
  property names joined with `.`; only string leaves are texts.
- `language`: the requested language tag, or `null`. The fallback language is always `en`.
- `params`: placeholder values. Only strings, integers, decimals, booleans and `null` are used, because their
  text form is defined identically in both implementations (invariant numbers, `true`/`false`, `null` as empty).
- `expected`: the exact translated text.

## Rules covered

- Lookup order: requested language, its base languages (`de-at` → `de`), `en`, then the key itself. Tags are
  case-insensitive and `_` counts as `-`.
- `{name}` is replaced when `name` (ASCII letters, digits, `_`) has a value; otherwise it stays as written.
- `{{` and `}}` produce literal braces. Other braces stay as written. Values are inserted verbatim.
