<!-- SPDX-License-Identifier: AGPL-3.0-only -->

# Spike S2: Stryker.NET with MSTest 4.x

Date: 2026-12-09. Host: Fedora, .NET SDK 11.0.100, runtime 11.0.0, OpenSSL 4, git 2.55 (repo uses SHA-256 object format).

## Versions

| Component | Version |
|---|---|
| `dotnet-stryker` (pinned in root `.config/dotnet-tools.json`) | 5.2.0 |
| MSTest.TestFramework / TestAdapter | 4.5.3 |
| Microsoft.NET.Test.Sdk | 18.13.0 |
| Sample library | `src/S2.Spike` (`net462;net11.0`), tests `tests/S2.Spike.Tests` (`net11.0`) |

Restore: `dotnet tool restore` (tool is a local, pinned tool).

## Recommended `stryker-config.json`

See `stryker-config.json` in this folder (run from the spike folder). Core settings:

```json
{
  "stryker-config": {
    "project": "S2.Spike.csproj",
    "target-framework": "net11.0",
    "test-projects": ["tests/S2.Spike.Tests.csproj"],
    "mutate": ["**/*.cs", "!**/*.g.cs", "!**/Generated/**", "!**/obj/**"],
    "ignore-methods": ["*Log*", "*.Trace", "Trace", "*Tracing*"],
    "reporters": ["json", "cleartext"],
    "thresholds": { "high": 100, "low": 100, "break": 100 },
    "concurrency": 4
  }
}
```

Notes:
- `mutate` globs are relative to the mutated project directory (so `src/Counter.cs` does not match, `**/Counter.cs` does).
- The `project` value is a file name (or suffix) inside the test project's reference graph, `test-projects` are paths relative to the cwd. Running from the spike folder works.
- The CLI option is `--test-project` (singular), the config key is `test-projects`.

## Command lines (exact)

All run from `spikes/s2-stryker-net`:

```bash
dotnet tool restore
# Full run (VSTest, recommended)
dotnet dotnet-stryker -f stryker-config.json
# Changed files only, git based (see problem 1 below)
dotnet dotnet-stryker -f stryker-config.json --since:main
# Changed files only, explicit patterns (works everywhere, also SHA-256 repos)
dotnet dotnet-stryker -f stryker-config.json --mutate "**/Counter.cs" --mutate "!**/Generated/**"
# MTP runner (preview)
dotnet dotnet-stryker -f stryker-config.json --test-runner mtp --test-project tests-mtp/S2.Spike.Tests.Mtp.csproj
```

Exit code: 0 on success, 2 when the score is below `break` (verified), 1 on build or usage errors, 134/139 on the git problems below.

## Answers

### 1. Multi-target, VSTest vs MTP

- `--target-framework net11.0` (or the config key) works against the `net462;net11.0` library. 16 mutants for the sample, about 11 s per run including build.
- **VSTest mode with MSTest 4.5.3 works** (Microsoft.NET.Test.Sdk + MSTest.TestAdapter, as in the foundation). Coverage-based test selection is active ("CoverageBasedTest", skips already covered blocks).
- **MTP mode works** (`--test-runner mtp`, test project with `OutputType=Exe`, `EnableMSTestRunner=true`, no Test SDK needed). Stryker prints a warning that its MTP runner is in preview. Same results, similar speed (about 11.6 s). See `tests-mtp/`.
- **Recommendation: VSTest for now.** It matches the foundation test projects and coverlet.collector, and Stryker flags MTP as preview. Revisit when Stryker drops the preview note or when the test projects move to MTP anyway.
- net462 is not mutated or tested in Stryker; it is only built as part of the project reference for the net11.0 test host. Running the net462 target would need Mono or Windows.

### 2. `--since`

- Works with a branch or commit (`--since:main`, `--since:<sha>`). In a plain repo the log shows `10 mutants got status Ignored. Reason: Removed by since filter` and `5 mutants will be tested because: Mutant changed compared to target commit`, only the changed file (Counter.cs) was mutated.
- **Problem 1: does not work in this environment.**
  1. LibGit2Sharp 0.31 ships a libgit2 that loads `libssl.so.3` at runtime. On this host only OpenSSL 4 exists, so the process dies with SIGSEGV (exit 139) as soon as `--since` is used. Workaround verified: point the loader to the system libgit2 (1.9.7) via a symlink named like the bundled one:
     `ln -s /usr/lib64/libgit2.so.1.9.7 <dir>/git2-5853918.so` and run with `LD_LIBRARY_PATH=<dir>`.
  2. With that workaround, this repo still fails: `LibGit2Sharp.LibGit2SharpException: unknown object format 'sha256'`. The repository uses `extensions.objectformat = sha256`, libgit2 1.9 is built without SHA-256 support. Reproduced in a fresh `git init --object-format=sha256`; a fresh sha1 repo works.
  - Consequence: `--since:main` is unusable in this repository today. Use `git diff --name-only main...HEAD -- '*.cs'` and pass the files as `--mutate` patterns (same approach as for StrykerJS). Verified: `--mutate "**/Counter.cs" --mutate "!**/Generated/**"` mutates only that file, everything else is `Removed by mutate filter`. The `--mutate` CLI values replace the config's `mutate` list, so repeat the exclusions.
  - A wrapper (`mutate:changed`) should: collect changed `.cs` files per project, skip when none, derive the project-relative glob, pass `--mutate` for each plus the generated-code exclusions.

### 3. Excluding logging and generated code

- `ignore-methods` (`*Log*`, `*.Trace`, `Trace`, `*Tracing*`) removed 4 mutants (the trace call statements and message strings) with `Removed by method filter`. Patterns match the invoked method name (wildcards allowed, case-insensitive); `*.Trace` matches `tracer.Trace(...)`. For `ITracingService.Trace` use `*Trace` or `*.Trace`.
- Generated code: `Generated/Model.g.cs` was never mutated, even without an exclusion in the first run (observed; Stryker skips auto-generated files by default). The `!**/*.g.cs` and `!**/Generated/**` patterns make it explicit and also cover files without a header.
- Caveat: `ignore-methods` also ignores mutations inside argument expressions of the matching call, which is exactly what we want for log text.

### 4. Rules mapping

| Rule | Stryker behavior | Verified |
|---|---|---|
| NoCoverage counts as survivor | NoCoverage mutants lower the score (not detected), so `break: 100` fails. Untested `Counter.Twice` gave 83.33 %, exit code 2. | yes |
| Timeout counts as killed | Stryker counts Timeout as detected (score = (Killed + Timeout) / valid mutants). The sample's loop mutants ended as Killed, not Timeout, so Timeout was not observed in a report. | by Stryker's score formula only |
| `break = 100` | `thresholds.break: 100` returns exit code 2 with message `Final mutation score is below threshold break`. | yes |
| Equivalent mutants | Comment directly at the code: `// Stryker disable once Equality : <reason>` (also `// Stryker disable Equality : reason` ... `// Stryker restore Equality`). The text after the colon is reported as the ignore reason (`Reason: value == max yields max either way`). | yes (score 88.89 % to 100 %) |

Caveat for `disable once`: it disables the whole mutator group on that statement. In the sample both Equality mutants on the line (`>` to `<` and `>` to `>=`) were ignored, although only `>=` is equivalent. Keep the statement minimal, or extract the comparison, so the ignore hides as little as possible. Stryker's `disable` comment needs a mutator name; use `all` only with very good reason.

Mutator names for the directive were not exhaustively verified; `Equality` was.

### 5. Locked restore, warnings as errors, analyzers

- Locked restore: `CI=true` triggers `ContinuousIntegrationBuild` and `RestoreLockedMode` from the root props. The Stryker run (initial `dotnet build` of the test project) succeeded with locked restore as long as `packages.lock.json` files are committed and current. A new test project (here `tests-mtp`) needs its lock file generated first (a normal `dotnet restore` writes it).
- TreatWarningsAsErrors and analyzers: Stryker's first step is a normal `dotnet build` of the test project, so **all analyzers run once on the unmutated code**. A violation there aborts the run (`Initial build failed`; hit with CA1720 on a sample method, exit 1). Good: Stryker then implies `check:fast` was clean.
- Mutated compile: Stryker compiles the mutated assembly in-process with Roslyn from the original project, without running analyzers or style rules. In all runs (also with `CI=true` and `-V debug`) the compilation succeeded the first time with no rollbacks, so analyzers/warnings-as-errors did not trip on mutants. Mutants that would not compile are dropped by Stryker (status CompileError, not counted), not reported as survivors.
- No switch to disable analyzers is needed. If one is ever required, do it via a dedicated build configuration, not env variables (props in `Directory.Build.props` override env properties).

### 6. Runtimes, report location

| Run | Time |
|---|---|
| Full, VSTest, 16 mutants | about 11 to 18 s (first run builds more) |
| Full, MTP | about 11.6 s |
| Changed files only (5 mutants) | about 16 s in a fresh copy (cold build) |

JSON report (mutation-testing-elements schema, `schemaVersion` 2): `StrykerOutput/<yyyy-MM-dd.HH-mm-ss>/reports/mutation-report.json`, relative to the cwd (or to `--output`/`-O`). Use `-O <dir>` to make the path predictable for scripts. `StrykerOutput/` is git-ignored here.

Parse example (statuses: Killed, Survived, NoCoverage, Timeout, Ignored, CompileError, RuntimeError):

```python
import json, glob
r = json.load(open(sorted(glob.glob("StrykerOutput/*/reports/mutation-report.json"))[-1]))
bad = [(f, m["location"]["start"]["line"], m["mutatorName"], m["status"])
       for f, d in r["files"].items() for m in d["mutants"]
       if m["status"] in ("Survived", "NoCoverage")]
```

A gate script should treat `Survived` and `NoCoverage` as failures, `Killed` and `Timeout` as ok, and list `Ignored` mutants with `statusReason` for review of justified ignores.

## Problems found

1. `--since` segfaults on hosts without OpenSSL 3 (libgit2 bundled with LibGit2Sharp), and fails with `unknown object format 'sha256'` on this repository (see 2). Needs either a SHA-1 repo, a Stryker/LibGit2Sharp release with SHA-256 support, or the `git diff` plus `--mutate` wrapper. Recommend the wrapper (also works in CI regardless of OpenSSL).
2. `disable once Equality` hides all Equality mutants of the statement.
3. MTP runner is flagged preview by Stryker.
4. German locale output of the .NET SDK is irrelevant to Stryker but log greps in scripts should not depend on localized text; use the JSON report.
5. The isolated analyzer set (`CA1707` for tests, `CA1716`, `CA1720`, `CA1822`) applies to the spike code as well, so spike code had to be written clean; `spikes/s2-stryker-net/.editorconfig` disables CA1707 for the test names because `tests/**` in the root `.editorconfig` does not match the spike path.
