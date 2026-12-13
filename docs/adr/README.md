# Architecture Decision Records

An ADR captures one significant decision: the context, what was decided, the consequences and when to reopen it. ADRs are written in English, numbered sequentially and never deleted; a changed decision is replaced by a new ADR and the old one is marked as superseded.

## How to add one

1. Copy [0000-template.md](0000-template.md) to the next number with a kebab-case name.
2. Fill in every section; keep it to roughly 15 to 40 lines.
3. Add a row to the index below and commit it with the change it concerns.

Status values: Proposed (depends on a spike or review), Accepted, Superseded.

## Index

| Number | Title                                                                                                                                     | Status             |
| ------ | ----------------------------------------------------------------------------------------------------------------------------------------- | ------------------ |
| 0001   | [Split license: MIT for libraries, AGPL for tools](0001-split-license.md)                                                                 | Accepted           |
| 0002   | [English as the project language](0002-english-project-language.md)                                                                       | Accepted           |
| 0003   | [Repository is the single source of truth](0003-repo-first.md)                                                                            | Accepted           |
| 0004   | [Linux first, no Windows runner](0004-linux-first.md)                                                                                     | Accepted           |
| 0005   | [Microsoft best practices take precedence](0005-microsoft-best-practices-first.md)                                                        | Accepted           |
| 0006   | [Dataverse Online only](0006-dataverse-online-only.md)                                                                                    | Accepted           |
| 0007   | [Managed solutions only, no patches, upgrade import](0007-managed-solutions-upgrade-import.md)                                            | Accepted           |
| 0008   | [Main solution plus per-feature developer solutions](0008-solution-layout-and-developer-solutions.md)                                     | Proposed           |
| 0009   | [Build and deploy before export](0009-build-and-deploy-before-export.md)                                                                  | Accepted           |
| 0010   | [Release branches and hotfix merge-back](0010-release-branches-and-hotfixes.md)                                                           | Accepted           |
| 0011   | [Early-bound only, one generator core, metadata snapshot](0011-early-bound-generator-and-snapshot.md)                                     | Accepted           |
| 0012   | [Test stack and own Dataverse testing library](0012-test-stack-and-dataverse-testing-library.md)                                          | Accepted           |
| 0013   | [Test platform: VSTest now, Microsoft Testing Platform after a spike](0013-test-platform-vstest-then-mtp.md)                              | Proposed           |
| 0014   | [Quality gates](0014-quality-gates.md)                                                                                                    | Accepted           |
| 0015   | [Internationalization with keys everywhere](0015-i18n.md)                                                                                 | Accepted           |
| 0016   | [Error keys and error types](0016-error-keys.md)                                                                                          | Accepted           |
| 0017   | [Plug-in registration by attribute as single source](0017-plugin-attribute-registration.md)                                               | Accepted           |
| 0018   | [Form-script runtime](0018-form-script-runtime.md)                                                                                        | Accepted           |
| 0019   | [Unified validation written in TypeScript, executed via Jint](0019-unified-validation-via-jint.md)                                        | Superseded by 0042 |
| 0020   | [MCP server](0020-mcp-server.md)                                                                                                          | Accepted           |
| 0021   | [Authentication separated from tools](0021-authentication-separation.md)                                                                  | Accepted           |
| 0022   | [OpenTofu for infrastructure](0022-opentofu.md)                                                                                           | Accepted           |
| 0023   | [GitHub Actions only, logic in the task runner](0023-github-actions-task-runner.md)                                                       | Accepted           |
| 0024   | [Project name, namespace and CLI name](0024-cli-name-and-trademark.md)                                                                    | Accepted           |
| 0025   | [.NET 11 everywhere](0025-dotnet-11.md)                                                                                                   | Accepted           |
| 0026   | [Configuration data in CMT format with deletion list](0026-cmt-format-and-deletion-list.md)                                               | Accepted           |
| 0027   | [Orchestrator and worker-agent development model](0027-agent-development-model.md)                                                        | Accepted           |
| 0028   | [No pull requests for now](0028-no-pull-requests-for-now.md)                                                                              | Accepted           |
| 0029   | [i18n runtime behaviour](0029-i18n-runtime-behaviour.md)                                                                                  | Accepted           |
| 0030   | [i18n generator](0030-i18n-generator.md)                                                                                                  | Accepted           |
| 0031   | [Metadata snapshot format and early-bound C# output](0031-metadata-snapshot-and-early-bound.md)                                           | Accepted           |
| 0032   | [MSAL.NET only for authentication](0032-msal-only-authentication.md)                                                                      | Accepted           |
| 0033   | [No ConfigureAwait in tool libraries](0033-no-configureawait-in-tools.md)                                                                 | Accepted           |
| 0034   | [Analyzers and lint rules](0034-analyzers-and-lint-rules.md)                                                                              | Accepted           |
| 0035   | [MCP defaults, metadata cache and schema resources](0035-mcp-defaults-and-metadata.md)                                                    | Accepted           |
| 0036   | [Build-time tooling dependencies are dev-only](0036-build-time-tooling-dependencies.md)                                                   | Accepted           |
| 0037   | [Plug-in runtime and test library target frameworks](0037-plugin-runtime-and-test-library-tfms.md)                                        | Accepted           |
| 0038   | [Solution source normalization, versioning, pack mapping and zip reproducibility](0038-solution-source-normalization-and-pack-mapping.md) | Accepted           |
| 0039   | [Early-bound TypeScript and form definitions](0039-early-bound-typescript-and-forms.md)                                                   | Accepted           |
| 0040   | [Typed Web API client over a transport interface](0040-typed-web-api-client.md)                                                           | Accepted           |
| 0041   | [Plug-in registration attributes and registration manifest](0041-plugin-registration-attributes-and-manifest.md)                          | Accepted           |
| 0042   | [Unified validation runtime: TypeScript rules, JSON bundle, Jint host](0042-unified-validation-runtime.md)                                | Accepted           |
| 0043   | [PCF test fake, reference control and PCF-free Web API client](0043-pcf-fake-and-reference-control.md)                                    | Accepted           |
| 0044   | [MCP write tools with two-step confirmation and the developer toolset](0044-mcp-write-tools-and-confirmation.md)                          | Accepted           |
| 0045   | [Scaffolding commands: dvt new](0045-scaffolding-commands.md)                                                                             | Accepted           |
| 0046   | [ALM commands: export, Dev deploy with lock, push, environment diff](0046-alm-export-deploy-lock-push-diff.md)                            | Accepted           |
| 0047   | [Container image and OpenTofu infrastructure skeleton](0047-container-image-and-infrastructure.md)                                        | Accepted           |
| 0048   | [Hosted MCP server over Streamable HTTP with Entra ID and app-only access](0048-hosted-mcp-server-over-http.md)                           | Accepted           |
| 0049   | [CI/CD pipelines of the project template](0049-template-pipelines.md)                                                                     | Accepted           |
| 0050   | [Configuration data tool (CMT-compatible)](0050-configuration-data-tool-cmt-compatible.md)                                                | Accepted           |
| 0051   | [Packaging: NuGet, npm, .NET tools and the dotnet new template](0051-packaging-nuget-npm-and-dotnet-new-template.md)                      | Accepted           |
| 0052   | [Registration check source generator](0052-registration-check-source-generator.md)                                                        | Accepted           |
| 0053   | [On-premises Dynamics 365 with Windows authentication over the Web API](0053-on-premises-windows-authentication-over-web-api.md)          | Accepted           |
| 0054   | [MCP customizing tools: ribbon, labels and external values](0054-mcp-customizing-tools.md)                                                | Accepted           |
| 0055   | [MCP tools for system views](0055-mcp-view-tools.md)                                                                                      | Accepted           |
| 0056   | [MCP tools for forms, placed where the client renders them](0056-mcp-form-tools.md)                                                       | Accepted           |
| 0057   | [Dev containers for the repository and the project template](0057-dev-containers.md)                                                      | Accepted           |
| 0058   | [Instructions for AI coding agents in the project template](0058-agent-instructions-in-the-project-template.md)                           | Accepted           |
| 0059   | [Kubernetes handlers triggered from Dataverse](0059-kubernetes-handlers.md)                                                               | Proposed           |
| 0060   | [MCP screenshot tool with a headless browser](0060-mcp-screenshot-tool.md)                                                                | Accepted           |
