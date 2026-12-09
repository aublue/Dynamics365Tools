<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Spike S5: Power Platform CLI (`pac`) on Linux, offline

Date: 2026-12-09. Host: Fedora 45, .NET SDK/runtime 11.0.100/11.0.0, Node 26.12.1, npm 11.20.0.
No Dataverse environment, no login, no sudo. Telemetry disabled.

## License note

The `Microsoft.PowerApps.CLI.Tool` NuGet package ships Microsoft proprietary license terms
(`LICENSE.md`: "MICROSOFT SOFTWARE LICENSE TERMS", requireLicenseAcceptance = true). It is not
open source. We use it only as a local build tool and never redistribute it (not in the repo, not in
release artifacts). A dev/build container may install it at image build time from NuGet.

## Install recipe (exact)

```
cd spikes/s5-pac-linux
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
dotnet new tool-manifest                          # this SDK wrote dotnet-tools.json at the folder root
dotnet tool install Microsoft.PowerApps.CLI.Tool  # resolved 2.16.1
dotnet pac telemetry disable                      # persisted in the user profile
dotnet pac                                        # "Version: 2.16.1+gf5bc887 (.NET 11.0.0)"
```

- Run as `dotnet pac ...` (or `dotnet tool run pac`) from any directory below the manifest.
- The tool targets net10.0 and carries `rollForward: Major` in its own runtimeconfig, so it runs
  on the .NET 11 runtime without `DOTNET_ROLL_FORWARD`. No env var is needed for that.
- Env vars used: `DOTNET_CLI_TELEMETRY_OPTOUT=1`, `DOTNET_NOLOGO=1`. pac telemetry is controlled
  with `pac telemetry disable`.
- `OPENSSL_CONF=<file>` re-enabling SHA-1 (see `openssl-sha1.cnf`) was needed on Fedora to build the
  strong-name-signed `net48` plugin project (see plugin row).
- This worktree sits inside another checkout whose parent `Directory.Packages.props` (central package
  management) leaked into the generated plugin project (NU1008). The spike folder has its own
  neutral `Directory.*.props/targets`. In the real repo, generated projects must opt out of central
  package management explicitly or live in a folder with such an override.

## Command groups (`pac`, 2.16.1)

admin, analytics, app-management, application, auth, authorization, canvas, catalog, code, connection,
connectivity, connector, copilot, copilot-studio, dynamics, env, environment-management, governance,
licensing, managed-identity, model, modelbuilder, monitoring-hub, notification-service, package,
pages, pcf, pipeline, plugin, power-apps, power-automate, power-fx, power-pages, resource-query,
solution, telemetry, tool, user-management, workflows-agent (plus `help`).
There is no `pac data` group in this version.

Legend: RUNS = works offline on Linux. AUTH = needs a profile/environment (fails with "No profiles
were found"; not exercised further). BROKEN = crashes or fails. N/A = not available on this platform.

## Table: command to Linux status

| Command | Linux status | Notes |
|---|---|---|
| `pac`, `pac <group> help` | RUNS | `--help` is not accepted on subcommands; call with missing arguments to get usage. |
| `pac telemetry disable/status` | RUNS | |
| `pac solution init` | RUNS | Creates `.cdsproj` (net462), `src/Other/{Solution,Customizations,Relationships}.xml`. |
| `pac solution pack` | RUNS | `--packagetype Unmanaged`, `Managed`, `Both`. `Both` writes `X.zip` (unmanaged) plus `X_managed.zip`. |
| `pac solution unpack` | RUNS | `Both` expects the unmanaged zip and finds the `_managed` sibling; passing the managed zip with `Both` errors. Managed-only unpack works. |
| pack/unpack round trip | RUNS | pack(unpack(zip)) gives byte-identical zip members (see determinism). |
| `pac solution add-reference` | RUNS | Adds a `ProjectReference` to the `.cdsproj`. A `net48` plugin referenced from the `net462` cdsproj fails restore (NU1201); target frameworks must match. |
| `pac solution version` | BROKEN (SIGSEGV) | With `--buildversion` or `--strategy` (any value, any `-sp` form) the process exits 139 with no output. Without a value it prints usage. Reproducible on .NET 11.0.0; ReadyToRun/TieredPGO/TieredCompilation/gcConcurrent switches did not help. Not tried on a .NET 10 runtime (not installed). Version bumps need our own tool or direct `Solution.xml` edits. |
| `dotnet build` of a `.cdsproj` | RUNS | Uses NuGet package `Microsoft.PowerApps.MSBuild.Solution` 1.x; emits `bin/<cfg>/<name>.zip` (managed by default). Needs NuGet access. |
| `pac solution import/export/clone/sync/list/delete/publish/upgrade/online-version/check/add-license/add-solution-component` | AUTH | Argument checks run; `list` fails with no profile. |
| `pac solution create-settings` | not tested | Takes a zip or folder; likely offline. |
| `pac pcf init` field, `-fw none` | RUNS | `npm install` and `npm run build` succeed (webpack 5, pcf-scripts 1.x); 225 MB node_modules. |
| `pac pcf init` field, `-fw react` | RUNS | Virtual React control (React 16.14, Fluent UI 9 as platform libraries) builds; 630 MB node_modules. `-t dataset` exists (not run). |
| `pac pcf push` | AUTH | `pcf version` not exercised. |
| `pac plugin init` | RUNS | net48 class library with `.snk`. The template has a duplicate `Microsoft.NETFramework.ReferenceAssemblies` reference that fails on the .NET 11 SDK (NU1504 as error); delete that line. |
| `dotnet build` of a plugin project | PARTIAL | Compile needs SHA-1 re-enabled for OpenSSL on Fedora (strong-name signing fails with `invalid digest`). With `OPENSSL_CONF=openssl-sha1.cnf`, `plug.dll` and `publish/` are produced. The NuGet pack step then fails with NU5017 ("package without dependencies and content"); `-p:GeneratePackageOnBuild=false` builds clean. Pack not solved in this spike. |
| `pac plugin push` | AUTH | |
| `pac modelbuilder build` | AUTH | Help works; needs `--outdirectory` and an environment. |
| `pac package init` | RUNS | Creates `.csproj` (net472), `PackageImportExtension.cs`, `PkgAssets/`. |
| `pac package add-reference` | RUNS | Adds a solution project reference. |
| `pac package add-solution`, `add-external-package` | not run past argument check | |
| `dotnet build` of a package project | RUNS | Produces `pkg.dll` (net472) with a warning that the PDPackage targets are unverified on this platform; no deployable zip came out of the plain build (not investigated). |
| `pac package deploy`, `db-sync` | AUTH | |
| `pac data` | N/A | Group does not exist in 2.16.1. |
| `pac tool list` | RUNS | Lists CMT, PD, PRT as not installed. |
| `pac tool CMT/PD/PRT` | N/A (expected) | Windows desktop tools; the launch form printed group help here. Not launched. |
| `pac tool admin/maker` | AUTH | Open a browser for the current environment. |
| `pac tool init-skills` | not run | Takes `--output`, `--skills`. |
| `pac canvas pack/unpack` | help only | Offline by design; `download/list/create` need auth. |
| `pac auth list` | RUNS | Reports no profiles. Other `auth` subcommands not used. |
| `env`, `admin`, `application`, `catalog`, `connection`, `connector`, `copilot*`, `pages`, `pipeline`, `model`, `managed-identity`, `power-*`, other preview groups | AUTH | Not exercised (no login allowed). |

## Determinism (pack/unpack)

Test solution: one web resource, `--packagetype Both`.

- Pack twice from the same folder: the zips differ in SHA-256 only because every entry carries the
  current time as modification time (2 s resolution). Entry names, order, compressed sizes and the
  bytes of every member are identical. Normalizing entry timestamps would make zips reproducible
  (a same-2-second repack was not tested).
- Unpack twice from the same zip: identical trees (`diff -r` clean).
- pack(unpack(zip)): all members byte-identical to the original, unmanaged and managed.
- Unpacked XML is written with UTF-8 BOM and LF line endings, whatever the source had (template
  files are CRLF without BOM). The normalizer should treat BOM and LF as pac's canonical form, and
  `.gitattributes` must not rewrite line endings in solution source.
- Unpacking the unmanaged and managed zips of the minimal solution yields the same file set.
- `fixtures/minimal-solution/src` unpacks back to itself byte for byte after pack with `Both`.

## Fixture

`fixtures/minimal-solution/`: `src/` (as emitted by `pac solution unpack`), `MinimalSpike.zip`
(unmanaged) and `MinimalSpike_managed.zip`. Content: solution manifest, empty customizations and one
JavaScript web resource (`spk_hello.js` plus `.data.xml`). The web resource and its RootComponent
entry were written by hand; the rest is generated by pac. No entities, forms, option sets, plugin
steps or translations, so it only exercises container layout.

## Recommendations

Repo tool manifest:
- Pin `Microsoft.PowerApps.CLI.Tool` to an exact version (2.16.1 here) in the repo tool manifest;
  bump deliberately and re-run the fixture round-trip tests on every bump.
- Usable on Linux today: `solution init/pack/unpack/add-reference`, `pcf init` with the npm
  toolchain, `package init`, `plugin init` (with the fixes above), plus online commands once auth exists.
- Needs our own tool or a workaround: `solution version` (crashes), reproducible zips (timestamp
  normalization after pack), plugin packaging (NU5017) and strong-name signing on hosts that block
  SHA-1, `modelbuilder` replacement (already planned), CMT/PD/PRT replacements.
- Wrap pac in a thin script that sets telemetry opt-out and treats exit code 139 as a hard failure.

Container:
- Use an image with .NET SDK 11 and a current Node LTS; install pac via `dotnet tool restore`
  (no root needed). Re-check the strong-name SHA-1 issue in that image; it is a Fedora crypto-policy effect.
- Keep pac in the dev/build image only (proprietary license); never in published images or packages.
- Pre-warm the NuGet cache (`Microsoft.PowerApps.MSBuild.Solution/.Plugin/.PDPackage`,
  `Microsoft.CrmSdk.CoreAssemblies`) and the npm cache (`pcf-scripts`; PCF projects pull hundreds of MB).
- Solution tooling tests should run against the fixture and need no network or login.
