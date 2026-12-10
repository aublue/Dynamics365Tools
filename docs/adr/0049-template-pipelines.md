# 49. CI/CD pipelines of the project template

- Status: Accepted
- Date: 2026-12-10

## Context

Projects created from `templates/dataverse-project` need pipelines that follow the ALM rules: managed solutions only
downstream, no patches, versions set only by the pipeline, build before pack, import as upgrade, and approvals before
test and production ([ADR 0007](0007-managed-solutions-upgrade-import.md), [ADR 0009](0009-build-and-deploy-before-export.md),
[ADR 0038](0038-solution-source-normalization-and-pack-mapping.md)). They must not need stored secrets.

## Decision

- **Two workflows** in `templates/dataverse-project/.github/workflows/`: `ci.yml` (pull request and `main`, no
  deployment) and `release.yml` (tag `vX.Y.Z` or manual run). A composite action `setup` installs Node, .NET and the
  local tools (`dvt`, `pac`, pinned in `.config/dotnet-tools.json`).
- **Verification in `ci.yml`:** `gen:check`, build, lint, tests with coverage gates, `dvt plugin manifest --check`,
  `dvt solution normalize --check`, vulnerability audit, optional project license script, gitleaks (pinned,
  checksum verified), then mapping, `pac solution pack` for unmanaged and managed, `normalize-zip` and artifact upload.
- **Versioning:** `release.yml` sets `X.Y.Z.<run number>` with `dvt solution version --set` in its checkout only. The
  version is never committed.
- **One artifact:** the managed zip is built once, checksummed and deployed unchanged to `test`, then `production`
  (`needs` chain). Both jobs use a GitHub Environment; required reviewers are repository settings, documented in the
  template README.
- **No secrets:** deployment authenticates with a federated credential (GitHub OIDC, subject bound to the environment).
  The job requests the OIDC token itself and hands a token file to `dvt solution deploy ... --stage-and-upgrade`.
  `id-token: write` exists only on the two deploy jobs; every other job has `contents: read`, the workflow default is
  empty.
- **Supply chain:** every external action is pinned by 40-hex SHA with a version comment; checkout never persists credentials.
- **Enforcement:** `tools/repo-checks/src/workflows.ts` lints the real template workflows in a unit test (pinned
  `uses`, no `pull_request_target`, explicit minimal permissions per job, no `secrets.`, no expressions in scripts, no
  echo of sensitive names, deploy jobs with environment and dependency). It runs as part of the TypeScript tests in `check:full`.

## Consequences

- Test and production cannot be changed outside the release workflow; a hotfix is a new tag from a release branch.
- The deploy command `dvt solution deploy` and the template layout (workspace `frontend`, `Acme.Plugins`, paths) are
  assumptions; the workflows were not run against a real GitHub repository or environment.
- A lint cannot see repository settings: reviewers on the environments must be configured by hand.

## Revisit when

- `dvt solution deploy` has a different option set than the workflow calls.
- A real Dataverse environment accepts the federated token flow (or needs `azure/login`).
- Deployment to more environments or a rollback path is needed.
