# 57. Dev containers for the repository and the project template

- Status: Accepted
- Date: 2026-12-13

## Context

Contributors and projects created with `dotnet new dataverse-project` need the same toolchain: the .NET SDK of
`global.json`, Node of `.nvmrc`, git, OpenTofu and the .NET tools of the tool manifest (`dvt`, `pac`). A dev container
([containers.dev](https://containers.dev)) gives that toolchain to VS Code, GitHub Codespaces and the `devcontainer`
CLI, with Docker as well as with rootless Podman on SELinux hosts such as Fedora. Containers have no keyring (Secret
Service), which the user token cache of the local tools requires (ADR 0032), and they must never contain secrets.

## Decision

- **Image.** `.devcontainer/Containerfile` starts from the digest-pinned `mcr.microsoft.com/dotnet/sdk:11.0` image,
  the same tag and digest as the build stage of `container/Containerfile` (ADR 0047). It is Microsoft-maintained,
  carries exactly the SDK band of `global.json` and already has git, curl and PowerShell. The
  `mcr.microsoft.com/devcontainers/*` images were not chosen: they add a second base to keep pinned and track .NET
  releases later. An Azure Linux base was not chosen either: the official Node.js binaries and most VS Code server
  tooling target glibc distributions with apt, and the distroless Azure Linux images have no shell. Dev container
  features are not used, because they download tools at build time without a checksum we control.
- **Pinned downloads.** Node.js (exact version of the `.nvmrc` major) and OpenTofu (the version and checksum of the
  CI `infra` job) are downloaded at build time and verified with SHA-256 before they are unpacked, for amd64 and
  arm64. Only `unzip` comes from the distribution's signed package repository.
- **User.** The image renames the UID 1000 user to `dev` (no sudo, no supplementary groups) and runs as that user.
  `updateRemoteUserUID` adapts the UID on Docker. With Podman, the Dev Containers extension and the `devcontainer`
  CLI add `--userns=keep-id` themselves, so files in the workspace keep the host user as owner. SELinux: `runArgs`
  sets `--security-opt label=disable` instead of relabelling the bind mount with `:Z`. Docker, Podman and Codespaces
  all accept that option, while `:Z` is Podman-only syntax and relabels the host checkout. The container is still
  confined by user namespaces and has no extra capabilities.
- **Caches.** Named volumes `d365tools-nuget-packages` and `d365tools-npm-cache` keep the NuGet package folder and
  the npm cache across rebuilds; repository and template projects share them (both are content-addressed). The
  folders exist in the image, so the volumes start owned by `dev`.
- **Post-create.** `dotnet tool restore && npm ci` in the repository; the template runs `npm install` instead of
  `npm ci` while the project has no `package-lock.json` yet (ADR 0051).
- **Editor.** Extensions: the C# extension (`ms-dotnettools.csharp`, Roslyn language server, no OmniSharp) without
  C# Dev Kit, whose license terms limit commercial use; ESLint, Prettier, EditorConfig, Vitest and OpenTofu. Format
  on save uses Prettier with the repository configuration (`prettier.requireConfig`), the C# formatter with
  `.editorconfig` for C#, and ESLint fixes on explicit save. Stryker needs no extension; reports are HTML files.
- **Secrets.** Nothing is baked in. `remoteEnv` forwards a fixed list of host variables by `${localEnv:...}`
  (`D365T_LIVE_*` for the live tests, `DVT_CLIENT_SECRET`, `DVT_LOCK_OWNER`, `DVT_MCP_PROFILE`); unset ones arrive
  empty and the tools treat empty as unset. Profiles reference secrets as `env:NAME` (ADR 0032); `keyring:NAME` does
  not work in a container. Codespaces secrets arrive as environment variables directly.
- **Token cache without keyring.** Inside a container the sign-in of user flows (device code, browser) fails with
  `connection.tokenCache.keyringUnavailable`, verified live. The message offered an unencrypted cache file, but no
  tool could switch it on. The CLI and the stdio MCP server now read `DVT_TOKEN_CACHE_UNENCRYPTED`: `1` or `true`
  (any case) allows the existing fallback, every other value keeps it off. The fallback logs a warning and writes the
  cache below `$XDG_CACHE_HOME/d365tools`, which in the dev container is not on a volume and disappears with the
  container. It is opt-in per session and never set by the dev container configuration. Non-interactive kinds
  (client secret or certificate via `env:NAME`, Windows authentication on-premises) need no cache and are preferred.
- **Template.** `templates/dataverse-project/.devcontainer` has a byte-identical `Containerfile` and its own
  `devcontainer.json` without repository paths. It is a tracked template file, so `pack:all` stages it unchanged;
  `pack:smoke` checks that the created project has it and that its configuration passes the check. The template
  package project now gives NuGet only the target folder as `PackagePath`: with the file name in the path, NuGet
  treated the extensionless `Containerfile` as a folder and packed `.devcontainer/Containerfile/.devcontainer/Containerfile`.
- **Checks.** `tools/repo-checks` tests that the base image is pinned and equals the server build image, matches the
  SDK band of `global.json`, that Node matches `.nvmrc`, that OpenTofu version and checksum match the CI pin, that the
  template `Containerfile` is identical, and that both `devcontainer.json` files build the `Containerfile`, use a
  non-root user, restore tools and packages after creation and set no secret-like variable to a literal value.
- **CI.** The nightly workflow builds both images with the `devcontainer` CLI, pinned as a root devDependency
  (`@devcontainers/cli`, MIT, no dependencies), and runs `dotnet`, `node` and `tofu` inside them. It is not part of
  the per-push workflow because the image build takes minutes and changes rarely.

## Consequences

- Updating the SDK image, Node or OpenTofu means changing the pin in one place and following the failing check to
  the others; the checksums for both architectures must be taken from the official checksum files.
- A Podman user needs nothing beyond `"dev.containers.dockerPath": "podman"`; `devcontainer up --docker-path podman`
  works from the command line. A git worktree checkout only works if its main repository is mounted as well, because
  the worktree's `.git` file points outside the workspace.
- The container has no memory limit of its own; `hostRequirements` asks Codespaces for 8 GB, local users can add
  `--memory` to `runArgs` in an untracked override or run `podman update --memory` on the container.
- The user token cache inside the container is either absent or unencrypted.

## Revisit when

- An official .NET 11 devcontainers image or an Azure Linux SDK image with glibc Node support becomes the better base.
- The tools support another encrypted token store that works without Secret Service.
