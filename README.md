# Dynamics365Tools

A toolkit for professional development with **Dynamics 365 / Microsoft Dataverse**. It runs entirely on **Linux**, follows a strict **repo-first** approach, and gives AI agents efficient access to Dataverse through an MCP server.

> **Status: working, not released.** The runtime libraries, the testing library, the generators, the analyzers, the
> `dvt` CLI, the MCP servers and the project template are implemented and tested offline; no package is published yet.
> The tools are verified live against Dynamics 365 CE 9.1 on-premises with Windows authentication; Dataverse online is
> not verified yet (see [Live verification](#live-verification)). Guides, command and tool reference are in the
> [wiki](https://github.com/aublue/Dynamics365Tools/wiki).

## Contents

- [What's included](#whats-included)
- [Guiding principles](#guiding-principles)
- [Building blocks](#building-blocks)
- [ALM workflow](#alm-workflow)
- [On-premises (Windows authentication)](#on-premises-windows-authentication)
- [Live verification](#live-verification)
- [Using the packages](#using-the-packages)
- [AI agents in derived projects](#ai-agents-in-derived-projects)
- [Prerequisites](#prerequisites)
- [Dev Container](#dev-container)
- [Repository layout](#repository-layout)
- [Roadmap](#roadmap)
- [Contributing](#contributing)
- [License](#license)
- [Trademarks](#trademarks)

## What's included

| Building block                | Purpose                                                                                                                                                                              |
| ----------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| **MCP server**                | Efficient wrapper around `IOrganizationService` for AI agents: read, write, metadata and developer tools, with safeguards                                                            |
| **Dataverse testing library** | Fakes for `IOrganizationService`, the plug-in execution context, the `Xrm` client API and the PCF context. Built on top of MSTest, NSubstitute and Vitest                            |
| **Code generators**           | Early-bound types for .NET and TypeScript from a versioned metadata snapshot, including form types, Custom APIs, environment variables and translation keys                          |
| **CLI**                       | Linux-capable companion to the Power Platform CLI: configuration data in CMT format, plug-in registration as code, merging developer solutions, fast push to Dev, plug-in trace logs |
| **Runtime libraries**         | Plug-in base with fluent context checks, form-script runtime with dependency injection, typed Web API client, translations, unified validation                                       |
| **Project template**          | Starting point for new Dataverse projects: plug-ins, Custom APIs, form scripts, web resources, PCF, pipelines, infrastructure as code                                                |

## Guiding principles

- **Repo-first:** The repository is the single source of truth. Every environment can be built from it. Target environments only receive build artifacts that trace back to a commit.
- **Linux first:** Development, build, tests and pipelines run without Windows.
- **Microsoft best practices:** Plug-ins, client API, PCF, ALM and Azure follow the official guidance. Where possible this is checked automatically (Solution Checker, Power Apps ESLint rules, Roslyn analyzers).
- **Early-bound only:** No schema names as strings, neither in the backend nor in the frontend.
- **Managed solutions only** outside Dev, **no patch solutions**.
- **Translatable:** All texts and error messages go through keys from i18n files.
- **High quality, checked by machines:** at least 90 % coverage, mutation testing without unjustified survivors, cyclomatic complexity of at most 8.
- **Efficient:** few round trips, lean responses, paging, metadata cache.

## Building blocks

### MCP server

- Exposes `Create`, `Retrieve`, `RetrieveMultiple`, `Update`, `Delete`, `Associate`/`Disassociate` and selected `Execute` requests.
- Metadata tools (`describe_entity`, `search_metadata`) and pre-validated queries with correction suggestions.
- **Read-only by default.** Writing has to be enabled explicitly. Allow/deny lists, row limits, two-step confirmation for destructive operations, protection for production environments.
- Authentication via OAuth (client secret, certificate, federated credentials, managed identity), username/password, browser login or device code.

### Plug-ins

Registration attributes on a `partial` plug-in class are the single source of its registration. A source generator
(part of `D365Tools.Analyzers`) derives the context check from them, and `PluginBase` runs it before `Execute`: message,
table, stage, mode and the images of the step. Only business conditions are left to the plug-in:

```csharp
[PluginStep(PluginMessage.Update, Account.EntityLogicalName, PluginStage.PreOperation,
    FilteringAttributes = new[] { Account.Fields.Name })]
[PluginImage(PluginImages.PreImage, PluginImageType.Pre, Account.Fields.Name)]
public sealed partial class AccountNamePlugin : PluginBase
{
    protected override void Execute(PluginExecution execution)
    {
        if (!execution.Context.Expect().NotReentrant().ShouldRun())
        {
            return;
        }

        Account pre = execution.Context.GetPreImage<Account>();
    }
}
```

Without attributes, the same checks are stated by hand with the fluent expectation:

```csharp
public sealed class AccountPlugin : PluginBase
{
    protected override void Execute(PluginExecution execution)
    {
        var context = execution.Context;
        context.Expect()
            .Message(PluginMessage.Update)
            .Stage(PluginStage.PreOperation)
            .Mode(PluginMode.Synchronous)
            .Entity<Account>()
            .NotReentrant()
            .HasPreImage(AccountImages.PreImage)
            .Validate();

        Account target = context.GetTarget<Account>();
        Account pre    = context.GetPreImage<Account>();
    }
}
```

A wrong registration (message, stage, mode, table, target, images) throws a translatable error. Conditions such as
`ChangedAny`, `ChangedAll`, `MaxDepth` and `NotReentrant` end the plug-in silently when checked with `ShouldRun()`:

```csharp
if (!context.Expect().Entity<Account>().ChangedAny(Account.Fields.Name).ShouldRun())
{
    return;
}

Account merged = context.GetMerged<Account>();       // pre-image overlaid with the target, no round trip
execution.AsUser().Update(new Account { Id = merged.Id, Description = merged.Name });
```

- Compiled for `net462` (Dataverse) and `net11.0` (tests on Linux). The runtime is compiled into each plug-in
  assembly through a shared project (`D365Tools.Runtime.Plugins.projitems`).
- Per-execution composition root (`ConfigureServices`), organization services only for an explicit identity
  (`AsUser()`, `AsInitiatingUser()`, `AsSystem()`), structured tracing.
- Errors reach the user as translated text with the error code, in the user's language; unexpected exceptions
  show a generic message with the correlation id and go to the trace log.
- Registration as code. Deployment exclusively through the managed solution.

### Form scripts

Each form has exactly **one entry point**. It is the only handler registered in the form editor:

```ts
// AccountMainForm.entry.ts
export const onLoad = createFormEntry<AccountMainFormContext>({
  scripts: [AddressScript, CreditCheckScript],
  services: [AccountService],
});
```

```ts
export class AddressScript implements IFormScript<AccountMainFormContext> {
  static inject = [Tokens.Logger, Tokens.AccountService] as const;
  constructor(
    readonly logger: ILogger,
    private readonly accounts: IAccountService,
  ) {}

  onChange = [on([Account.Fields.Name, Account.Fields.Address1_Line1], this.updateDescription)];

  private updateDescription(ctx: FieldEventContext<AccountMainFormContext>): void {
    /* … */
  }
}
```

- A DI container resolves dependencies between scripts and runs the handlers in the correct order.
- All form events (`onLoad`, `onSave`, `onPostSave`, `onChange`, `onPreSearch`, tabs, subgrids, business process flow) are available as optional handlers.
- Built with **webpack**. Entry points are discovered automatically and the output is deterministic.

### Unified validation

Validation logic is written **once in TypeScript**. It runs directly in the browser and on the backend through the JavaScript engine [Jint](https://github.com/sebastienros/jint), behind a typed C# host (a generated facade per rule set will follow). Shared test vectors make sure both sides validate identically.

### Translations

- i18n files are compiled **into the bundles and as embedded resources into the DLLs** at build time.
- A **Custom API for translation** serves Power Automate and canvas apps.
- Keys are generated as typed constants. The build checks completeness and placeholders.

## ALM workflow

```
Shared Dev environment                  Repository                         Target environments
(developer solutions)                   (single source of truth)

  build + deploy      ◄────────────  code components
  export              ────────────►  unpacked solutions  ──► feature branch
                                     merge into the
                                     main solution
                                            │
                                            ▼
                                     build managed solution ──► Test ──► Prod
                                     (+ configuration data)      backup, smoke tests
```

- **Developer solutions:** Every developer works in their own solution within a shared Dev environment. The pipeline merges them into the main solution.
- **Build first, then export:** Before every export, all code components are built from the repository state and deployed to Dev.
- **Parallel hotfixes:** `main` for ongoing development, `release/<major>.<minor>` for hotfixes. Every hotfix is merged back into `main`.
- **Configuration data** in CMT format, versioned and sorted in the repository.
- **Infrastructure as code** for Azure components (Functions, Service Bus, Key Vault, Application Insights, Storage).

## On-premises (Windows authentication)

Dynamics 365 Customer Engagement 9.1 on-premises servers that only accept Windows authentication work from Linux
with the `windows` authentication kind (ADR 0053). The tools then use the Web API (`api/data/v9.1/`) with the managed
.NET NTLM implementation instead of `ServiceClient`; no Kerberos setup and no `gss-ntlmssp` are needed.

```bash
export CRM_PASSWORD='...'   # or keep it in the keyring and use keyring:NAME
dvt auth profile add onprem --kind windows --url http://crm.contoso.local/contoso \
  --username 'CONTOSO\jane' --secret-reference env:CRM_PASSWORD --type dev
dvt auth whoami onprem
```

- The URL is the organization root; `http` is accepted for this kind only.
- `dvt auth login` does not apply (there is no token); `dvt auth whoami` tests the connection.
- Supported are the requests the tools send (CRUD, queries, associate, set state, ExecuteMultiple, ExecuteTransaction,
  metadata, solution export and import, publish). Any other request fails with `connection.webApi.requestUnsupported`.
- Accounts with an empty or whitespace-only password cannot sign in, because .NET refuses NTLM without a password.
- `npm run test:live` runs the smoke tests in `tests/integration/D365Tools.OnPremises.Smoke` against a real server
  when `D365T_LIVE_URL` (organization root), `D365T_LIVE_USER` and `D365T_LIVE_PASSWORD` are set; otherwise they are
  skipped. They create and delete records and import a small solution, so use a development organization only.

## Live verification

Everything is unit-tested offline against fakes. On top of that, the following was run against a real server:

| Area                                                                                                                                                                                                       | Dynamics 365 CE 9.1 on-premises (Windows authentication)    | Dataverse online |
| ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------- | ---------------- |
| Web API client with direct managed NTLM: WhoAmI, RetrieveVersion, metadata, CRUD, lookups, paging, `$batch`, ExecuteMultiple, ExecuteTransaction, associate, SetState, solution export, import and publish | verified (smoke tests)                                      | not verified     |
| MCP customizing tools (ribbon export and import, labels, external values), view tools, form tools                                                                                                          | verified (smoke tests; form positions checked in a browser) | not verified     |
| MCP `capture_screenshot` (form, tab, control with mask, view, command bar, dashboard, German interface)                                                                                                    | verified (smoke tests)                                      | not verified     |
| `dvt auth profile add --kind windows`, `dvt auth whoami`, `dvt data export`, `dvt data diff`                                                                                                               | verified by hand                                            | not verified     |
| `dvt data import --apply`, `dvt push`, `dvt solution deploy` with a lock in a pipeline, PCF registration on import                                                                                         | not verified                                                | not verified     |
| OAuth sign-in (Entra ID), hosted MCP server over HTTP with Entra ID                                                                                                                                        | not applicable                                              | not verified     |
| Jint inside the plug-in sandbox                                                                                                                                                                            | not verified                                                | not verified     |

The smoke tests live in `tests/integration/D365Tools.OnPremises.Smoke` and run with `npm run test:live` (see
[On-premises](#on-premises-windows-authentication)).

## Using the packages

The runtime, the testing library, the analyzers, the tools and the project template are packages (ADR 0051). All share
one version, set in `Directory.Build.props`. Nothing is published yet: `npm run pack:all` writes every package and its
CycloneDX SBOM to `artifacts/packages`.

| Package                                                      | Kind                                | License       |
| ------------------------------------------------------------ | ----------------------------------- | ------------- |
| `D365Tools.Templates`                                        | `dotnet new dataverse-project`      | MIT           |
| `D365Tools.Runtime.Plugins`                                  | NuGet source package for plug-ins   | MIT           |
| `D365Tools.Runtime.Errors`, `.Runtime.I18n`                  | NuGet libraries                     | MIT           |
| `D365Tools.Runtime.Validation`                               | NuGet library (Jint host)           | MIT           |
| `D365Tools.Testing`, `D365Tools.Testing.Data`                | NuGet test libraries                | MIT           |
| `D365Tools.Analyzers`                                        | Roslyn analyzers                    | MIT           |
| `D365Tools.Cli` (`dvt`)                                      | .NET tool                           | AGPL-3.0-only |
| `D365Tools.Mcp.Host` (`d365tools-mcp`), `D365Tools.Mcp.Http` | .NET tools (MCP server)             | AGPL-3.0-only |
| `@d365tools/*` runtime and testing packages                  | npm (ES2022, with type definitions) | MIT           |

A new project from the template:

```bash
dotnet new install D365Tools.Templates
dotnet new dataverse-project -o Contoso.Crm
cd Contoso.Crm
dotnet tool restore && npm install
npm run gen:check && dotnet test backend/Plugins.Tests && npm test
```

With local packages instead of a registry, add `artifacts/packages` as a NuGet source (with package source mapping
for `D365Tools.*`) and install the `@d365tools/*` tarballs from there. `npm run pack:smoke` does exactly that in a
temporary folder and builds and tests the new project. The plug-in project references `D365Tools.Runtime.Plugins`,
which compiles the plug-in, error and translation runtime into the signed `net462` assembly, so Dataverse loads a
single assembly; the `net11.0` test flavour uses `D365Tools.Runtime.Errors` as a package.

## AI agents in derived projects

Every project made from the template ships instructions for AI coding agents (ADR 0058), so Claude Code, GitHub
Copilot, Cursor, Codex and other agents work to the same quality bar as the people on the team:

- `AGENTS.md` at the project root is the single source: project map, golden rules (repository first, Dev-only
  changes, managed downstream, no secrets or personal data), the definition of done with exact commands, short
  playbooks for the common tasks and a "never do" list. One `AGENTS.md` per area (`backend`, `frontend`, `pcf`,
  `solutions`, `configdata`, `infra`) holds the details.
- Thin adapters only point to it: `CLAUDE.md` (imports `@AGENTS.md`), `.github/copilot-instructions.md` and
  `.cursor/rules/agents.mdc`. Four Claude Code skills in `.claude/skills/` order the steps of the most common
  playbooks.
- `.mcp.json`, `.vscode/mcp.json` and `.cursor/mcp.json` start the MCP server (`d365tools-mcp`, a local tool of the
  project) against the connection profile `dev`, read-only. Writes need `--allow-write` and the user's confirmation.

A drift check in `tools/repo-checks` (unit test, part of `check:fast` and `check:full`) verifies every `dvt` command
and option, npm script, MCP option and tool, analyzer id, package and path the agent docs name, and that the
adapters only point to `AGENTS.md`.

## Prerequisites

| Tool                       | Purpose                              |
| -------------------------- | ------------------------------------ |
| .NET SDK 11                | Tools, generators, tests             |
| Node.js (LTS)              | TypeScript, webpack, Vitest          |
| Power Platform CLI (`pac`) | Packing and unpacking solutions, PCF |
| Terraform or OpenTofu      | Infrastructure (optional)            |
| podman or Docker           | Development container (optional)     |

Plug-ins target .NET Framework 4.6.2 and are built on Linux using reference assemblies. No Windows machine is required.

## Dev Container

`.devcontainer/` holds a [dev container](https://containers.dev) with the pinned toolchain: the .NET SDK of
`global.json`, Node of `.nvmrc`, git, PowerShell and OpenTofu (checksum-verified). After creation it runs
`dotnet tool restore && npm ci`. The NuGet packages and the npm cache live in named volumes, so rebuilds are fast.
Projects created with `dotnet new dataverse-project` get the same container. Background: [ADR 0057](docs/adr/0057-dev-containers.md).

- **VS Code:** "Dev Containers: Reopen in Container". **Codespaces:** create a codespace (8 GB RAM recommended).
- **Podman (rootless, also on Fedora with SELinux):** set `"dev.containers.dockerPath": "podman"` in VS Code. The
  extension adds `--userns=keep-id`; the configuration disables SELinux labelling for this container, so no `:Z`
  relabel of the checkout is needed.
- **Command line:** `npx devcontainer up --workspace-folder . --docker-path podman`, then
  `npx devcontainer exec --workspace-folder . --docker-path podman npm run check:fast`.
  To cap memory, run `podman update --memory 8g <container>`.

**Secrets** are never part of the image. The container forwards these host variables when they are set:
`D365T_LIVE_URL`, `D365T_LIVE_USER`, `D365T_LIVE_PASSWORD` (live tests), `DVT_CLIENT_SECRET`, `DVT_LOCK_OWNER` and
`DVT_MCP_PROFILE`. Export them on the host before you open the container. In Codespaces, set them as Codespaces secrets.
Connection profiles must reference secrets as `env:NAME`, because there is no keyring in the container (`keyring:NAME`
does not work). Copy `~/.config/d365tools/profiles.json` into the container if you need it there; it holds no secrets.

**Token cache:** user sign-ins (device code, browser) need a keyring for the token cache and fail in the container
with `connection.tokenCache.keyringUnavailable`. Prefer client secret, certificate or (on-premises) Windows
authentication there. If you need a user sign-in, `export DVT_TOKEN_CACHE_UNENCRYPTED=1` for that shell. The cache
is then stored unencrypted in `~/.cache/d365tools` inside the container and is gone when the container is removed.

## Repository layout

```
src/
  runtime/     Runtime libraries for consuming projects        (MIT)
  testing/     Dataverse testing library                        (MIT)
  tools/       MCP server, CLI, generators, analyzers           (AGPL-3.0)
templates/     Project template for new Dataverse projects      (MIT)
tests/         Tests, shared validation vectors, integration tests
infra/         Infrastructure as code
docs/adr/      Architecture decision records
container/     Container image of the hosted MCP server
.devcontainer/ Dev container (VS Code, Codespaces, Podman)
```

## Roadmap

All phases below are implemented. Next up are live checks against Dataverse online and the Kubernetes handlers
([ADR 0059](docs/adr/0059-kubernetes-handlers.md), proposed).

| Phase | Scope                                                                                                                          |
| ----- | ------------------------------------------------------------------------------------------------------------------------------ |
| 0     | Foundation: build configuration, analyzers, CI skeleton, license and security checks                                           |
| 1     | Feasibility spikes: Jint in the plug-in sandbox, mutation testing, multi-targeting on Linux, `pac` on Linux, merging solutions |
| 2     | Test foundation, error and i18n core, minimal generator                                                                        |
| 3     | Dataverse testing library, part 1                                                                                              |
| 4     | Authentication and MCP server (read-only)                                                                                      |
| 5     | `IOrganizationService` fake and write tools for the MCP server                                                                 |
| 6     | Code generators                                                                                                                |
| 7     | Project template backend and ALM pipelines                                                                                     |
| 8     | Frontend and translations                                                                                                      |
| 9     | Unified validation                                                                                                             |
| 10    | Azure components and hosted MCP server                                                                                         |
| 11    | Template distribution and documentation                                                                                        |

## Contributing

- Changes are made on feature branches and merged into `main` after review. No direct commits to `main` or `release/*`.
- Commit messages follow [Conventional Commits](https://www.conventionalcommits.org/).
- Every source file carries an SPDX license header matching its folder.
- Third-party code is not copied into the repository. New dependencies must pass the automated license check.
- Significant decisions are recorded as ADRs in `docs/adr/`.

### Common commands

- `npm run check:fast`: format check, lint, typecheck, TypeScript tests, .NET build, `gen:check` and .NET tests. Use while working.
- `npm run check:full`: everything in `check:fast` plus the 90 % coverage gates (Vitest and .NET) and `mutate:changed`. Must be green before a change is done.
- `npm test`: TypeScript tests with coverage thresholds.
- `npm run lint` / `npm run format`: run ESLint / apply Prettier.
- `npm run gen` / `npm run gen:check`: run the generators for the project template (`templates/dataverse-project/d365tools.config.json`), or check that the generated files are up to date (exit code 1 and a list of differing files). `check:fast` and `check:full` run `gen:check`. Pass further options after `--`; `npm run gen -- --help` lists them. Sample configurations live in `tests/fixtures/generator/sample/` (translations) and `tests/fixtures/generator/earlybound/` (early-bound C# and TypeScript).
- `npm run pack:all`: pack every NuGet and npm package and the template into `artifacts/packages`, with one SBOM per package. Publishes nothing.
- `npm run pack:smoke`: `pack:all`, then create a project from the template outside the repository and build and test it against the local packages only (about a minute plus restore time; not part of `check:full`, runs nightly).
- `npm run mutate:changed`: mutation testing on changed files (placeholder until the Stryker setup lands).
- `npm run test:live`: live smoke tests against an on-premises server (see [On-premises](#on-premises-windows-authentication)); skipped without the `D365T_LIVE_*` variables and not part of `check:full`.

The check commands print one summary line on success and only the failing step's output on failure. Add `--json` (`node scripts/check.ts fast --json`) for machine-readable results.

## License

This repository uses a split license:

| Part                                                                             | License                                   |
| -------------------------------------------------------------------------------- | ----------------------------------------- |
| `src/runtime/`, `src/testing/`, `templates/` and code produced by the generators | [MIT](https://opensource.org/license/mit) |
| Everything else, in particular `src/tools/` (MCP server, CLI, generators)        | [AGPL-3.0](LICENSE)                       |

Projects built on the template, using the runtime libraries or containing generated code can therefore be licensed freely. Generator output is not covered by the AGPL.

## Trademarks

Microsoft, Dynamics 365, Dataverse, Power Platform, Power Apps and Power Automate are trademarks of the Microsoft group of companies. This is an independent community project. It is not affiliated with, endorsed by or sponsored by Microsoft.
