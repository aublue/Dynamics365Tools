# 47. Container image and OpenTofu infrastructure skeleton

- Status: Accepted
- Date: 2026-12-10

## Context

The MCP server ([ADR 0035](0035-mcp-defaults-and-metadata.md), [ADR 0044](0044-mcp-write-tools-and-confirmation.md))
only has a stdio host today. Hosting needs a reproducible container image and infrastructure that is described as code.
No Azure subscription is used yet, so everything here must be verifiable without cloud access.

## Decision

- **Image:** `container/Containerfile` is multi-stage: the .NET 11 SDK image builds and publishes `D365Tools.Mcp.Host`
  (framework-dependent), the `runtime:11.0-azurelinux3.0-distroless` image runs it. There is no `noble-chiseled` tag
  for .NET 11, so the distroless Azure Linux variant is the minimal runtime. Both base images are pinned by digest.
  The image runs as the non-root user 1654, holds no secrets, and works with a read-only root file system. OCI labels
  carry version, revision and an SBOM reference (`SBOM_REF` build argument) for the release pipeline to fill.
- **Lint:** hadolint is not part of the toolchain. `tools/repo-checks` contains a small Containerfile lint (multi-stage,
  digest pins, non-root `USER`, no `ADD` of URLs, no secret-like `ENV`/`ARG`, exec-form `ENTRYPOINT`) that runs as a
  unit test against the real file.
- **Hosting target:** Azure Container Apps rather than App Service. It scales to zero, takes an image by digest, supports
  user-assigned managed identity natively and needs no plan to manage.
- **Infrastructure:** OpenTofu ([decision 2](../../README.md)), HCL that Terraform also understands. Modules under
  `infra/modules` (identity, log-analytics, key-vault, network, container-app), environment `infra/environments/dev`.
  The provider version is pinned exactly. The remote state backend (`azurerm` with Azure AD auth) is a template; real
  values live in untracked files.
- **Secrets:** the Key Vault module creates no secret values, so none land in the state. The workload authenticates with a
  user-assigned managed identity that only gets `Key Vault Secrets User`.
- **Verification without cloud:** CI installs OpenTofu from a pinned, checksum-verified download and runs
  `tofu fmt -check` and `tofu init -backend=false` plus `tofu validate`. `plan`, `apply` and `destroy` are never run in CI
  or by agents; `apply` needs explicit human approval.

## Consequences

- The skeleton was written without a local OpenTofu binary; the first CI run is the first `validate`. The provider lock
  file (`.terraform.lock.hcl`) must be generated with `tofu init` and committed in a follow-up by a person with OpenTofu.
- The HTTP transport and the authentication of the hosted server are not built; the container app has no ingress yet.
- tflint is not yet part of the checks.

## Revisit when

- The HTTP host exists (ingress, authentication, app-only or on-behalf-of).
- A test or production environment is created (private networking, Key Vault network rules).
