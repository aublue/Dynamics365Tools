<!-- SPDX-License-Identifier: MIT -->

# Dataverse project template

See `backend/README.md` and `pcf/README.md` for the code areas. This file describes what is shared. Instructions for AI
coding agents (Claude Code, GitHub Copilot, Cursor, Codex) are in `AGENTS.md`; the MCP server is configured in
`.mcp.json`, `.vscode/mcp.json` and `.cursor/mcp.json` for the connection profile `dev`.

## Dev container

`.devcontainer/` gives VS Code, GitHub Codespaces and the `devcontainer` CLI the pinned toolchain: .NET SDK 11, Node,
git, PowerShell and OpenTofu. After creation it runs `dotnet tool restore` (`dvt`, `pac`) and installs the npm
packages (`npm ci` once `package-lock.json` is committed). With Podman, set `"dev.containers.dockerPath": "podman"`;
the configuration works rootless and on SELinux hosts. No secrets are part of the image: `DVT_CLIENT_SECRET` and
`DVT_LOCK_OWNER` are forwarded from the host, and connection profiles reference secrets as `env:NAME` because there
is no keyring in the container. User sign-ins need `DVT_TOKEN_CACHE_UNENCRYPTED=1` there; the token cache is then
stored unencrypted inside the container only.

## Pipelines

Two GitHub Actions workflows live in `.github/workflows/`. All actions are pinned by commit SHA, no workflow uses
`pull_request_target`, every job declares its own minimal `permissions`, and no workflow uses repository secrets.
`tools/repo-checks` lints these rules against the real files.

| Workflow      | Trigger                                   | What it does                                                                                                                                                                                                                                                                                                |
| ------------- | ----------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `ci.yml`      | pull request, push to `main`              | restore, `gen:check`, build, lint, tests with coverage gates, `dvt plugin manifest --check`, `dvt solution normalize --check`, vulnerability audit, secret scan, `dvt solution mapping`, `pac solution pack` (unmanaged and managed), `dvt solution normalize-zip`, upload of the zips. It deploys nothing. |
| `release.yml` | tag `vX.Y.Z` or manual run with a version | computes `X.Y.Z.<run number>`, sets it with `dvt solution version --set` (in the checkout only), builds and packs the **managed** zip once, then deploys that same zip to `test` and, after that succeeded, to `production`.                                                                                |

Rules the pipelines enforce:

- **Versions come from the pipeline only.** Nobody commits a solution version; the release run sets it.
- **Build before export/pack, managed downstream only.** Test and production receive only the managed zip built by
  the release run. There are no patch solutions and no manual hotfix imports.
- **Import is an upgrade:** `dvt solution deploy ... --stage-and-upgrade` imports the new version as a holding
  solution and applies the upgrade, so components removed from the solution are removed in the target.
- **The same artifact is deployed everywhere**; its SHA-256 is verified before each deployment.

### Required repository settings

1. **Environments** `test` and `production` (Settings, Environments). Add **required reviewers** to both (for
   `production`, at least one person who did not start the run, and enable "Prevent self-review"). Limit deployment
   branches and tags to `main` and `v*`.
2. **Variables** (per environment, not secrets): `D365_ENVIRONMENT_URL` (for example
   `https://contoso-test.crm4.dynamics.com`), `D365_TENANT_ID`, `D365_CLIENT_ID` (application ID of the app
   registration for that environment).
3. **Federated credentials**: one Microsoft Entra app registration per environment, with a federated credential of
   type "GitHub Actions" and subject `repo:<owner>/<repo>:environment:test` (respectively `:environment:production`),
   issuer `https://token.actions.githubusercontent.com`, audience `api://AzureADTokenExchange`. Register the app as an
   application user in the Dataverse environment with a security role that may import solutions. There is no client
   secret, so nothing can leak or expire.
4. **Branch protection** on `main`: require the `ci` checks (`verify`, `secrets`).
5. **Actions settings**: workflow permissions default to read-only; allow only pinned actions of the used owners.

### Expected tools and scripts

- `.config/dotnet-tools.json` pins `dvt` (`d365tools.cli`), the MCP server `d365tools-mcp` (`d365tools.mcp.host`) and `pac`
  (`microsoft.powerapps.cli.tool`).
- Root `package.json` scripts used: `gen:check`, `lint` (optional), optional `license:check`; workspaces `frontend`
  with `build` and `test` (coverage gate in its vitest config). The .NET coverage minimum is `DOTNET_COVERAGE_MINIMUM`.
- `dvt solution deploy` (with `--stage-and-upgrade`, `--federated-token-file`, `--environment-url`, `--tenant`,
  `--client-id`) is provided by the tools; the release workflow only calls it. The workflow requests the GitHub OIDC
  token itself, writes it to a private file in `RUNNER_TEMP` and removes it afterwards.
- Names such as `Main`, `Acme.Plugins` and `frontend/dist/Main/WebResources` are set in the `env` block at the top of
  each workflow; change them when you rename the solution or the plug-in project.

### Releasing

1. Merge to `main` with a green `ci`.
2. Tag `vX.Y.Z` (or start `release` manually with the version). The run builds, then waits for the reviewers of `test`.
3. After the test deployment is verified, the reviewers of `production` approve the second job.

## Configuration data

Reference and configuration data live in `configdata/` in the format of the Configuration Migration tool (ADR 0026
and 0050 of the tools): `data_schema.xml` lists the tables and fields, `data.xml` holds the records and
`deletions.json` lists records to deactivate or delete. The sample transports the settings table `acme_setting` of
`metadata/tables/acme_setting.json`; records match by id, then by the `updateCompare` field `acme_name`.

- **Change the schema by hand or with the Configuration Migration tool**; `data.xml` is written by the export.
  Review both like code. No secrets, personal data or environment-specific values belong there.
- **Change data in Dev, then export:** `dotnet tool run dvt -- data export --profile dev` rewrites `data.xml`
  deterministically.
- **Check:** `dotnet tool run dvt -- data diff --profile dev` exits with 1 when Dev and the repository differ.
- **Rebuild Dev:** `dotnet tool run dvt -- data import --profile dev` shows the plan; add `--apply` to run it (it holds
  the deployment lock, set `DVT_LOCK_OWNER`). Records that only Dev has are listed and kept.
- **Remove records:** add them to `deletions.json` (table, id, `deactivate` or `delete`, note) and remove them from
  `data.xml`; keep the entry until every environment has imported it.
- **Exchange with the Windows tool or `pac data`:** `dotnet tool run dvt -- data convert --data configdata --out
data.zip` writes a CMT zip; `--data data.zip --out configdata` reads one back.
- **Pipeline step:** in each deploy job of `release.yml`, import the data right after the solution, with the same
  federated token, before the token file is removed (the application user needs create, read and write privileges on
  the transported tables, and delete privileges for deletions):

```bash
dotnet tool run dvt -- data import --apply --data configdata \
  --environment-url "$D365_ENVIRONMENT_URL" --tenant "$D365_TENANT_ID" --client-id "$D365_CLIENT_ID" \
  --federated-token-file "$token_file"
```
