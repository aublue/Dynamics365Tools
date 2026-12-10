# 46. ALM commands: export, Dev deploy with lock, push, environment diff

- Status: Accepted (live behaviour unverified)
- Date: 2026-12-10

## Context

[ADR 0009](0009-build-and-deploy-before-export.md) requires that the current code is built and deployed to Dev
before a developer solution is exported, and that the environment matches the repository when a task ends.
[ADR 0008](0008-solution-layout-and-developer-solutions.md) shares one Dev environment between developers and asks for
a deployment lock. [ADR 0038](0038-solution-source-normalization-and-pack-mapping.md) keeps built binaries out of
solution source and [ADR 0041](0041-plugin-registration-attributes-and-manifest.md) deferred registering a manifest.
No Dataverse environment was available; everything is tested against substitutes of `IOrganizationServiceAsync2`, the
solution packager and an in-memory lock.

## Decision

- **New library `src/tools/D365Tools.Alm`** (AGPL) behind `IAlmService`; `dvt` only parses options, applies the
  environment guard, connects and renders. Platform table and column names live in one internal `SystemTables` class:
  these system tables are not part of a project's generated early-bound model.
- **Environment guard.** With a profile, `solution deploy`, `push web`, `push plugin` and `lock` run only against `dev`
  profiles; test, build and production profiles are refused outright (exit code 4, `alm.guard.environmentNotAllowed`).
  Test and production get managed artifacts from the pipeline only (pipeline deploy below). The read-only `solution export` and `env diff` refuse non-Dev profiles unless
  `--allow-non-dev` is given.
- **Export (`dvt solution export <solution> --out <folder>`).** The build precondition is a freshness check, not a
  build run: every build output (`--plugin-assembly name=path`, the web resource folder with
  `registration-summary.json` and the files it lists) must exist and be newer than every file below the `--source`
  folders (`bin`, `obj`, `node_modules`, `dist` and dot folders skipped). Running the build stays with the task runner,
  so the tool needs no build configuration. Then `ExportSolution` runs twice (unmanaged and managed), both zips are
  unpacked with `--packagetype Both` into a temporary folder, normalized (ADR 0038), and exported binaries that the
  pack mapping replaces are removed. Such a binary must equal its build output byte for byte, otherwise the export fails
  (`alm.export.binaryMismatch`): the environment holds something other than the build. Only components contained in
  the solution are matched, because a developer solution holds a part of the project. Last, the repository folder is
  made equal to the result (`.gitkeep` kept) and the added, changed and removed files are reported.
- **Packager.** `ISolutionPackager` with `PacSolutionPackager`, which runs `dotnet tool run pac solution unpack|pack`
  (pack and unpack are proven on Linux, ADR 0038). The project lists the tool in its tool manifest.
- **Deploy (`dvt solution deploy <folder>`).** Dev only receives the unmanaged developer solution: the folder is packed
  unmanaged with a generated mapping file (build outputs instead of the removed binaries), the deployment lock is taken,
  `ImportSolutionAsync` runs (`OverwriteUnmanagedCustomizations = false`, `PublishWorkflows = true`) and the system job
  is polled every 5 seconds for at most 30 minutes; failed or canceled jobs report the job message. Managed solutions
  for downstream environments are built by the pipeline only. Nothing is published after the import, because
  "publish all" would also publish other developers' unpublished work in the shared environment.
- **Pipeline deploy.** `dvt solution deploy <managed zip>` with `--environment-url`, `--tenant`, `--client-id`,
  `--federated-token-file` and optionally `--stage-and-upgrade` is the only way to Test and production, called by the
  release workflow of the template (ADR 0049). Any of these options switches to pipeline mode, and then all four
  connection options are required; the profile, build output and lock options are refused. The connection is built in
  memory with the federated (workload identity) credential, so there is no stored profile and no prompt; it is treated
  as a production profile with explicit write permission. The zip must be a managed solution (`Managed` = 1 in
  `solution.xml`, `alm.deploy.notManaged` otherwise). `--stage-and-upgrade` uses `StageAndUpgradeAsync` (ADR 0007),
  without it `ImportSolutionAsync` runs; both poll the system job as above. No lock: these environments are changed by
  the release workflow only, which runs one at a time.
- **Deployment lock.** `DeploymentLock` over a pluggable compare-and-swap `ILockStore`: one owner (a caller-chosen
  name from `--lock-owner` or `DVT_LOCK_OWNER`, no user data), acquisition time and expiry (`--lock-minutes`, default
  15). A free, expired or own lock can be taken; a lease releases it on dispose, also after a failure. `dvt lock status`
  shows it, `dvt lock release --confirm <owner>` releases a foreign lock only when the confirmation names the current
  owner. Stores: `InMemoryLockStore` (tests) and `EnvironmentVariableLockStore`, which keeps the lock as the value row
  of an environment variable (default schema name `dvt_DeploymentLock`, created once per environment by an admin; no
  table is assumed). The value row exists only while the lock is held; its id is derived from the definition id, so
  concurrent creates collide on the id, and replace and delete use `IfRowVersionMatches`.
- **Push web (`dvt push web --webresources <dist>`).** Reads `registration-summary.json`, compares the SHA-256 of each
  built file with the content in Dev (one query), uploads only changed web resources and publishes exactly those with
  `PublishXml`, under the lock. Web resources missing in Dev are an error: they arrive through the solution. `--dry-run`
  only reports.
- **Push plugin (`dvt push plugin --manifest <file> --assembly <dll>`).** Dry run by default; `--apply` executes. The
  desired state comes from the manifest and the built assembly (whose name must match), the actual state from at most
  four queries. Records are created and updated with the manifest's deterministic ids; an assembly with the same name
  and another id is a conflict. Steps and images not in the manifest are deleted; assemblies and plug-in types are never
  deleted (a type may carry a custom API). The plan runs as one `ExecuteTransaction`. Steps that run as another user or
  use a configuration key are refused until the per-environment key mapping exists. Custom APIs are not pushed.
- **Environment diff (`dvt env diff --solution-folder <dir>`).** Exports the solution as above into a temporary folder
  (no build check, nothing written) and compares it with the repository, plans each `--manifest` (content compared when
  its assembly is among `--plugin-assembly`), and compares the web resource hashes. Exit code 1 on any difference;
  `--json` gives the full difference.
- **Root npm scripts** `push:web`, `push:plugin` and `env:diff` call `dvt` with the template's paths. They need a `dev`
  profile and are not part of `check:full`.

## Consequences

- Exports and deploys never carry binaries that differ from the build, and the shared Dev environment is changed by one
  caller at a time.
- Each environment needs the lock variable definition once; without it every locked command fails with
  `alm.lock.variableMissing`.
- The packager's own output is not shown (only its exit code), because the process runner discards it.

## Unverified (no live environment)

- `ExportSolution`, `ImportSolutionAsync` and `StageAndUpgradeAsync` polling, the federated token flow of a real
  pipeline, `PublishXml` and `ExecuteTransaction` against a real environment;
  large solutions may need `ExportSolutionAsync`.
- That `environmentvariablevalue` supports optimistic concurrency and rejects a second value row; if not, the platform
  reports an error and the lock fails closed.
- That an exported plug-in assembly and web resource are byte-equal to the uploaded build output.
- The write shape of steps (`eventhandler`, message filter by `primaryobjecttypecode`) and of assembly updates.
- `pac` as a local tool in projects; unpacking with `--packagetype Both` was verified on Linux, the rest was not.

## Revisit when

- A live Dev environment is available for an integration test category.
- The per-environment mapping of run-as user keys and configuration keys exists, or custom APIs need pushing.
- Export of large solutions times out.
