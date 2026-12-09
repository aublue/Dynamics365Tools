# 29. i18n runtime behaviour

- Status: Accepted
- Date: 2026-12-09

## Context

The .NET and TypeScript runtimes translate texts and format errors. Both must behave identically, so that a
text produced in a plug-in and in a form script is the same. Shared test vectors (`tests/i18n-vectors`) pin the
behaviour; this record states the rules behind them.

## Decision

- **Fallback chain:** requested language, then its base languages (`de-at` then `de`), then the fallback
  language `en`, then the key itself. Tags are trimmed, lower-cased, and `_` counts as `-`. A null or blank
  language means the fallback language. Missing translations are reported to an optional diagnostics hook.
- **Placeholders:** `{name}` with ASCII letters, digits and `_`, case-sensitive. `{{` and `}}` produce literal
  braces. **Unknown placeholders stay as written**, as do malformed or unclosed braces. Values are inserted
  verbatim and never formatted again.
- **Values:** null is empty text, **booleans are lower case** (`true`/`false`), numbers use invariant
  formatting (`.` decimal separator, no grouping, round-trip precision for floating point).
- **Error message format:** `text (code)`, where the code is the translation key. If no translation exists, the
  message is the code alone.
- **No free-text exception constructors:** errors and exceptions are created from a key and placeholder values
  only; the exception message is the error code. Programming errors keep the standard exceptions.
- **LCID mapping (TypeScript):** the default language provider reads the user's `languageId` from the Xrm
  global context lazily, never at import time, and maps it with a small table (1033 `en`, 1031 `de`, plus a
  few common languages). Unknown LCIDs yield no language, so the fallback applies.
- **Tree-shaking (TypeScript):** each key is an individually exported catalog entry, so a bundle contains only
  the keys it imports.

## Consequences

- Both runtimes pass the same vectors; a rule change means changing the vectors and both implementations.
- JavaScript cannot tell integers from floating-point values, so numbers use the shortest round-trip form
  with .NET style exponents. Values of very large magnitude (at or above 1e15) may differ from .NET and are
  outside the shared vectors.

## Revisit when

- More languages need a larger LCID table or a different source for the user language.
