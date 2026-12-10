# D365Tools.Alm

ALM operations for developer solutions in the shared Dev environment, used by `dvt`. License: AGPL-3.0-only. Target
framework: `net11.0`. Decisions: ADR 0046.

> **Live behaviour unverified.** Everything is unit-tested against substitutes of `IOrganizationServiceAsync2`, the
> solution packager and an in-memory lock; no real Dataverse environment has been used yet.

- `IAlmService` / `AlmService`: export, deploy, push of web resources and plug-ins, environment diff, lock status and
  release. The caller checks the environment first with `EnvironmentGuard` (Dev only for writing operations).
- `Export`: build freshness check, export of the unmanaged and managed solution, unpack (`--packagetype Both`),
  normalization, removal of binaries that the pack mapping replaces with build outputs, folder diff.
- `Deploy`: unmanaged pack with a generated mapping file and `ImportSolutionAsync` with job polling; for pipelines,
  import of a managed zip (`ImportSolutionAsync` or `StageAndUpgradeAsync`) without a lock.
- `Locking`: `DeploymentLock` over a compare-and-swap `ILockStore`; `EnvironmentVariableLockStore` keeps the lock in
  the value row of an environment variable, `InMemoryLockStore` serves tests.
- `Push`: web resources by content hash with `PublishXml` for changed ones only; plug-in registration from the
  manifest (deterministic ids, dry-run plan, one transaction).
- `Packaging`: `ISolutionPackager`; `PacSolutionPackager` runs `dotnet tool run pac solution pack|unpack`.

Errors are `D365Exception`s with `alm.*` keys; the English texts are in `i18n/en.json`.
