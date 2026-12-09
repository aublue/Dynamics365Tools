<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Spike S7: Jint for unified validation

Environment-free part (no Dataverse). Machine: Linux, 14 cores, .NET SDK 11.0.100, Jint 4.18.2 (BSD-2-Clause), Acornima 1.9.1.

## What was built

- `js/validation.js`: simulated compiled ES2022 output (`validateIban`, `validateAccount`, JSON-in/JSON-out `__invoke`), errors are `{ key, params }` i18n keys. Uses optional chaining, `??`, spread, regexes, replace-with-callback.
- `host/` (`net11.0;net462`): `ScriptValidator` pre-parses once with `Engine.PrepareScript` (`Prepared<Script>`), creates a constrained engine per call, calls `__invoke` with a JSON string and returns a JSON string.
- `tests/` (MSTest, net11.0): functional tests plus one test per limit, using `js/hostile.js`. All 11 tests pass.
- `bench/`: Stopwatch harness for a true fresh-process cold start.

## Limits (all verified by tests)

| Limit | Setting | Observed on trigger |
|---|---|---|
| Timeout | 2 s (test uses 300 ms) | `TimeoutException`, fired in ~300 ms |
| Max statements | 1,000,000 | `StatementsCountOverflowException` |
| Recursion | 64 | `RecursionDepthOverflowException`; depth 30 works |
| Memory | 32 MB (`LimitMemory`) | `MemoryLimitExceededException` after ~150 ms |
| RegExp | `RegexTimeoutInterval` 250 ms (test 100 ms) | catastrophic `/^(a+)+$/` throws `RegexMatchTimeoutException` (not wrapped) |

Notes: the memory limit is based on allocation counters of the current thread, so it is approximate and relies on `GC.GetAllocatedBytesForCurrentThread`; it is a guard, not a hard cap. Because timeout and statement limits are independent, the timeout and memory tests disable the statement limit to isolate the one under test. Limits reset on every `Invoke`, so a reused engine does not accumulate. Hosts must map the five exception types to one error.

## Performance (Release, net11.0)

| Measurement | Result | Budget |
|---|---|---|
| Cold, fresh process (PrepareScript + new engine + execute + first call, JIT included) | 640 to 720 ms (3 runs); ~455 to 475 ms with ReadyToRun | 500 ms |
| ... of which first `Engine.PrepareScript` call | 400 to 500 ms | |
| ... of which engine creation + script execute | 43 to 71 ms | |
| ... of which first call | 137 to 155 ms (15 to 45 ms ReadyToRun) | |
| Cold when the Jint type system is already loaded (new engine per call) | median 0.23 ms, p95 0.4 ms, max 14 ms | |
| Warm, reused engine | median 0.07 ms, p95 0.14 ms, max 5 ms | 20 ms |

Findings:
- Warm budget is met by a factor of ~100, even with a new engine per call (0.4 ms). A stateless plug-in (new engine per call, shared prepared script) is therefore fine.
- The process-level first-use cost is a one-off of ~0.4 to 0.5 s dominated by the first Jint call (not Acornima parsing, which takes ~36 ms on its own). ReadyToRun barely changed it, so it is mostly type loading / static initialisation of the 2.7 MB assembly rather than JIT. It misses the 500 ms budget on a plain JIT run and only just meets it with R2R. In a sandbox it happens once per worker process, but the budget "cold <= 500 ms" should be reworded as "first call in a process" with an expected 0.5 to 0.8 s, or measured on the real sandbox (net462, no R2R, likely slower).
- Running under the test host: the first test took ~590 ms, consistent.

## net462

- Jint 4.18.2 ships `lib/net462`, `netstandard2.0`, `netstandard2.1`, `net8.0`, `net10.0`. Acornima ships `net462`, `netstandard2.0`, etc. Both build for `net462` with reference assemblies (`dotnet build host -f net462` works on Linux; host uses only APIs available on net462).
- The net462 build was only compiled, not executed (no Mono/Windows runner here).

### Closure to ship in a plug-in package (net462)

| Assembly | Version (NuGet) | File size | License |
|---|---|---|---|
| Jint.dll | 4.18.2 | 2.70 MB | BSD-2-Clause |
| Acornima.dll | 1.9.1 (1.9.3 is current) | 0.37 MB | BSD-3-Clause |
| System.Memory.dll | 4.5.5 | 0.14 MB | MIT |
| System.Buffers.dll | 4.5.1 | 0.02 MB | MIT |
| System.Numerics.Vectors.dll | 4.5.0 | 0.12 MB | MIT |
| System.Runtime.CompilerServices.Unsafe.dll | 6.0.0 | 0.02 MB | MIT |

Total about 3.3 MB, plus our own assembly. On net11.0 only Jint and Acornima are needed. Note the lock file resolved `System.Memory` -> `Unsafe 4.5.3`, but Acornima pins `6.0.0` (higher wins, 6.0.0 is what is copied). BSD-2/BSD-3/MIT are permissive and fit the license matrix for MIT parts. Both BSD licenses need the copyright notice in the attribution report; Acornima (BSD-3-Clause) is an addition to the dependency list not mentioned for Jint alone.

## Dataverse sandbox facts and risks

Verified from public Microsoft docs (Build and package plug-in code, 2026-07):
- Plug-in assemblies must target .NET Framework (net462) and a single assembly cannot exceed **16 MB**. The limit is documented per assembly; I found no documented size limit for the NuGet plug-in package as a whole (mark **uncertain**). Our closure is ~3.3 MB, far below.
- Dependent assemblies via plug-in package are supported; ILMerge is not supported. Signing is not required in packages (but if any assembly is signed, all dependencies must be signed; Jint/Acornima are unsigned in these builds, so do not sign ours). Unmanaged code is not supported. Do not rely on the sandbox's `System.Text.Json`.
- All projects in the package must be SDK style (they are).

Not verified (pages did not state it; treat as risks to test in the environment):
1. Partial trust / CAS in the sandbox: Jint uses reflection (for CLR interop, which we do not use) and `System.Linq.Expressions`/`Reflection.Emit`-based paths only in optional features. Needs a smoke test that `new Engine()` plus `Execute` runs in the sandbox with interop disabled (default).
2. Dynamic code: Jint 4 may use `System.Reflection` and compiled delegates in some intrinsics; `RegexOptions.Compiled` (uses Reflection.Emit) must not be used. Our config does not set it; confirm Jint's regex conversion does not.
3. Memory limit relies on `GC.GetAllocatedBytesForCurrentThread` / thread allocation counters; check it works in the sandbox (may throw security exceptions or not be available on .NET Framework 4.6.2 in the same form). The statement and timeout limits are the fallback.
4. Timeout in Jint uses a `Timer` plus cancellation checks; threads/timers might be restricted. Test in the sandbox.
5. Cold start on net462 without R2R/NGEN is likely worse than the measured 0.65 s; first call in a sandbox worker may add 0.5 to 1 s. A pre-parsed script can be held in a static field (immutable, thread-safe), engines per call.
6. Sandbox plug-in execution limit is 2 minutes in general (known from docs elsewhere; not re-verified here) so our 2 s timeout is well within it.
7. Version drift: Jint API for limits and `PrepareScript` changes between majors; pin the version through central package management and lock files.

## Recommendation

**Go, with conditions.**
- Functionality, limits, JSON interop, preparsing and warm performance (~0.1 to 0.4 ms) are all fine. The dependency closure is small (6 assemblies, ~3.3 MB, all permissive).
- Condition 1: re-define the cold budget (first call in a process takes ~0.65 s unoptimised, ~0.47 s with R2R on net11.0); accept that or measure again in the sandbox.
- Condition 2: the sandbox smoke test (risks 1 to 4) in a real Dev environment must pass before Phase 9 depends on it. If it fails (security exceptions, no timer or allocation counter), fall back to plan B (declarative rules); the statement and recursion limits alone give weak protection.
- Keep the regex dialect restrictions: Jint maps JavaScript RegExp onto .NET `Regex`, so the shared test vectors must cover every used expression.
