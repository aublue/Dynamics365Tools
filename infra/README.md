# Infrastructure (OpenTofu)

Azure hosting for the MCP server, described as code. See [ADR 0047](../docs/adr/0047-container-image-and-infrastructure.md)
and, for ingress and authentication of the hosted server, [ADR 0048](../docs/adr/0048-hosted-mcp-server-over-http.md).

## Layout

- `modules/identity`, `log-analytics`, `key-vault`, `network`, `container-app`: small modules with validated variables.
- `environments/dev`: composition, `dev.tfvars.example` and `backend.hcl.example` (templates, no real ids).

## Plan locally

1. Install OpenTofu 1.9 or newer. Sign in with `az login` (your own identity; no keys in files).
2. Copy `dev.tfvars.example` to `dev.tfvars` and `backend.hcl.example` to `backend.hcl` (both ignored by git) and fill them in.
3. `tofu fmt -check -recursive`, then `tofu init -backend-config=backend.hcl` and `tofu validate`.
4. `tofu plan -var-file=dev.tfvars` and review the output.

Without cloud access use `tofu init -backend=false` and `tofu validate` only. CI does exactly that.

## Rules

- `tofu apply` and `tofu destroy` against a real environment require explicit human approval and are never run by agents or CI.
- No secrets in `.tf` or `.tfvars` files. Use managed identity; secrets live in Key Vault and are set outside OpenTofu.
- Provider versions are pinned exactly; commit `.terraform.lock.hcl` once generated.

## Image

Build from the repository root: `podman build -f container/Containerfile -t d365tools-mcp .`
Reference the pushed image in `dev.tfvars` by digest. The image runs the HTTP host on port 8080; the container app
exposes it through internal ingress (HTTPS) and probes `GET /healthz`. The server's app registration (audience,
role) is created outside OpenTofu and only referenced in `dev.tfvars`.
