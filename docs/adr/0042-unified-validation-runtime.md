# 42. Unified validation runtime: TypeScript rules, JSON bundle, Jint host

- Status: Accepted
- Date: 2026-12-10
- Supersedes: [ADR 19](0019-unified-validation-via-jint.md)

## Context

Validation rules must run in form scripts and, unchanged, in plug-ins. ADR 19 proposed TypeScript rules executed by
Jint on the server, with limits and a performance budget. Spike S7 (`spikes/s7-jint/RESULT.md`) recommended "go,
with conditions": warm calls take 0.07 to 0.23 ms, but the first call in a process takes 0.64 to 0.72 s (above the
500 ms budget), the net462 closure is six assemblies of about 3.3 MB, Jint maps JavaScript regular expressions onto
.NET, and the sandbox behaviour of the timeout, the memory limit and Jint's reflection paths is unverified.

## Decision

**Rules (`@d365tools/validation`, MIT).** A rule is a pure, synchronous function over a plain record snapshot
(`{ column: value }`) that returns failures `{ key, args, field? }`: a translation key, JSON scalar placeholder values
and the column. Rules never produce text. Tables are described by `defineTable(logicalName, { column: kind })` (the
generator will emit these descriptors next to the `Fields` constants). Built-in combinators: `required`, `maxLength`,
`range` (both bounds, `min` or `max` only, each with its own key), `pattern` (flags `i` and `m` only), `when`,
`crossField`, `all`. A rule set runs its rules in order; `createValidator` serves several tables. Absent and `null`
values are the same; blank texts and empty lists count as missing.

**Determinism is enforced by lint.** `validationRulesLintConfig()` applies to `*.rules.ts`, `*.rules.entry.ts` and the
package core: no clock, `Math.random`, `Intl`, locale-dependent string functions, browser, Node or platform globals,
no imports except relative files and `@d365tools/validation` (type imports are allowed), no lookbehind, Unicode
property escapes, `g`/`y`/`u`/`v`/`s`/`d` flags or `new RegExp`, no `async`/`await` and no `this`.

**Bundle.** `createValidationBundleConfig` (`@d365tools/webresource-build`) builds a rules entry into one ES2017 script
without module loader, chunks, DOM or source maps. It assigns the entry's exports to the global `d365Validation`; the
entry exports `validate(table, recordJson) → resultJson` from `createJsonEntry`. The JSON contract is versioned
(`{ version: 1, table, known, failures }`). The build is deterministic, writes an optional banner line after
minification and enforces a size budget (16 KB by default; the template's account bundle is about 3 KB).

**Form adapter (`@d365tools/validation/form`).** `createValidationScript(ruleSet)` returns a form script for the
form runtime. On change of a column it validates the record read from the form and shows or clears the
notification of that column on all its controls. On save it shows the failures of every column and cancels the save
with the first failure (form notification through `preventDefault`). Texts come from the injected translator;
`validationMessages` holds the built-in texts.

**Plug-in host (`D365Tools.Runtime.Validation`, MIT, `net462;net11.0`).** A library, not shared items, because Jint
has to ship as a dependent assembly in the plug-in package anyway; it is never ILMerged.

- `ValidationScript` holds the bundle (embedded resource of the plug-in assembly, or source text such as the unsecure
  configuration) and parses it once, lazily, with `Engine.PrepareScript`. The parsed script is immutable and
  thread-safe, so a plug-in keeps it in a `static readonly` field. This is the one allowed piece of shared state; the
  stateless-plug-in analyzer (D365T005) reports only mutable static fields, so it accepts it without suppression.
- `RecordValidator` creates **a new engine for every validation** and executes the prepared script in it, so no
  JavaScript state survives between calls or threads. This costs about 0.5 to 0.7 ms per validation in the tests
  (well below the 20 ms warm budget) and avoids a cached engine, which would be mutable shared state.
- Every engine runs with limits: 2 s, 1,000,000 statements, recursion depth 64, 32 MB memory, 250 ms per regular
  expression (`ValidationLimits.Default`). The timeout is implemented by Jint, not by plug-in code, so the plug-in
  needs none of the APIs D365T006 bans (`Thread.Sleep`, `Task.Run`); no CLR interop is enabled.
- `RecordSnapshot` turns a row (for updates `GetMerged<T>()`, for creates `GetTarget<T>()`) into the snapshot JSON:
  money and decimals as numbers, choices as numbers, lookups as `{ id, logicalName }`, dates as UTC ISO text, columns
  in ordinal order. It reads the attribute collection generically, as the generic tools do.
- Failures are read back from the JSON result. `ThrowIfInvalid` throws the first failure as a `D365Exception` with
  its key, its values and the column as `field`; the plug-in runtime translates it. A table without rules is
  `validation.unknownTable`. A broken bundle, a JavaScript error, an exceeded limit or a result outside the contract
  is `validation.scriptFailed` with a `reason` code; the original exception is kept as inner exception for the log.
- `ValidationTextCatalog` holds the texts of the built-in keys and of the host keys (en, de) and can be combined
  with the project's generated catalog. It is hand-written in the generated shape until the runtime texts have
  resource files.

**Parity.** `tests/validation-vectors/*.json` hold records with the expected failures and the expected texts of every
used key. Vitest runs them against the rule sources and against the built bundle in a bare VM context; MSTest runs the
same files through Jint and the same bundles. The bundles under `tests/validation-vectors/generated/` are committed:
the Vitest file snapshot fails when a rebuild differs (update with `vitest -u`), so the .NET side always runs the
current rules. The vectors cover every combinator and every regular expression feature in use (ASCII-only `\w` and
`[0-9]`, `\s` with no-break space, `i` and `m` flags, `trim`); Jint matched JavaScript in all of them.

**Spike conditions.**

1. Cold budget: measured again in the tests, the first validation in a fresh test process takes 0.61 to 0.63 s
   (Debug, net11.0, JIT), the same as the spike. The budget is therefore "first call in a process: about 0.5 to
   0.8 s, warm: at most 20 ms"; the performance test asserts the warm median and logs both values.
2. Sandbox smoke test: still open. It must pass in a Dev environment before plug-ins depend on the validation
   (engine creation, the timeout timer and the memory limit's allocation counters under partial trust). If it
   fails, plan B of ADR 19 (declarative rules) applies.
3. Regular expressions: restricted by lint and by `pattern`, and every expression used is covered by the vectors.
4. Dependencies: Jint 4.18.2 (BSD-2-Clause) is pinned centrally. On net462 the plug-in package ships Jint, Acornima
   1.9.1 (BSD-3-Clause), System.Memory 4.6.3, System.Buffers 4.6.1, System.Numerics.Vectors 4.6.1 and
   System.Runtime.CompilerServices.Unsafe 6.1.2 (MIT; the repository pins newer patch versions than the spike
   listed). The plug-in SDK reference is private, because the plug-in project references it and the sandbox
   provides it. The license check covers all of them.

## Consequences

- One rule source, two runtimes; the vectors are the contract between them and must grow with every new rule or
  regular expression.
- A plug-in that validates updates must register a pre-image with every column its rules read, because absent
  columns count as missing.
- The server reports one failure (the first) per save; the form shows all of them.
- Changing a rule needs a rebuild of the committed vector bundles, which the tests enforce.

## Revisit when

- The sandbox smoke test fails or the cold start becomes a problem (cache the engine per thread, or plan B).
- The generator emits table descriptors (shared with the Web API client) and a typed C# facade per rule set; the
  hand-written column kinds in the template descriptor (column names already come from the generated `Account.Fields`) and the generic `RecordValidator.Validate(Entity)` call are then replaced.
- Server messages need the column's display label, which requires translated column labels.
- A `Validate` Custom API is added.
