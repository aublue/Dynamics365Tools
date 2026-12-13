<!-- SPDX-License-Identifier: MIT -->

# Infrastructure and Azure components

Area rules for `infra/` and for Azure code of the project. The project rules in `../AGENTS.md` apply first. The
folder starts empty; add OpenTofu configurations here when the project needs Azure resources.

## Infrastructure as code

- Azure resources are created only through code in this folder, never by hand in the portal.
- Before every commit: `tofu fmt -check`, `tofu validate` and `tflint` without findings.
- Every change is reviewed as a `tofu plan` first. **Never run `tofu apply` or `tofu destroy` against a real
  environment without the explicit approval of a person**, and never against Test or Production from a workstation.
- Pin provider and module versions and commit `.terraform.lock.hcl`.
- No secrets in `.tf` or `.tfvars` files and no resources that put secrets into the state: prefer managed identities
  and federated credentials; secrets that must exist live in Key Vault. `*.tfvars` files with real values are not
  committed (only `*.tfvars.example`). The state backend is encrypted and access-restricted.
- Least privilege for application users in Dataverse and for managed identities.

## Azure code

- Azure Functions use the isolated worker model. Triggers and handlers are thin: they take the input and call
  services. Azure SDKs are used behind own interfaces only, so the code runs and tests without Azure.
- Sign in with managed identity; no secrets in code, `local.settings.json` or app settings.
- Errors use translation keys like the rest of the project; logs and telemetry carry keys, parameters and a
  correlation id, never personal data.
- The same quality gates apply: tests, 90 % coverage, no surviving mutants, complexity at most 8.
