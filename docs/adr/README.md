# Architecture Decision Records

An ADR captures one significant decision: the context, what was decided, the consequences and when to reopen it. ADRs are written in English, numbered sequentially and never deleted; a changed decision is replaced by a new ADR and the old one is marked as superseded.

## How to add one

1. Copy [0000-template.md](0000-template.md) to the next number with a kebab-case name.
2. Fill in every section; keep it to roughly 15 to 40 lines.
3. Add a row to the index below and commit it with the change it concerns.

Status values: Proposed (depends on a spike or review), Accepted, Superseded.

## Index

| Number | Title                                                                                                                                     | Status   |
| ------ | ----------------------------------------------------------------------------------------------------------------------------------------- | -------- |
| 0001   | [Split license: MIT for libraries, AGPL for tools](0001-split-license.md)                                                                 | Accepted |
| 0001   | [Split license: MIT for libraries, AGPL for tools](0001-split-license.md)                                                                 | Accepted |
| 0002   | [English as the project language](0002-english-project-language.md)                                                                       | Accepted |
| 0002   | [English as the project language](0002-english-project-language.md)                                                                       | Accepted |
| 0003   | [Repository is the single source of truth](0003-repo-first.md)                                                                            | Accepted |
| 0003   | [Repository is the single source of truth](0003-repo-first.md)                                                                            | Accepted |
| 0004   | [Linux first, no Windows runner](0004-linux-first.md)                                                                                     | Accepted |
| 0004   | [Linux first, no Windows runner](0004-linux-first.md)                                                                                     | Accepted |
| 0005   | [Microsoft best practices take precedence](0005-microsoft-best-practices-first.md)                                                        | Accepted |
| 0005   | [Microsoft best practices take precedence](0005-microsoft-best-practices-first.md)                                                        | Accepted |
| 0006   | [Dataverse Online only](0006-dataverse-online-only.md)                                                                                    | Accepted |
| 0006   | [Dataverse Online only](0006-dataverse-online-only.md)                                                                                    | Accepted |
| 0007   | [Managed solutions only, no patches, upgrade import](0007-managed-solutions-upgrade-import.md)                                            | Accepted |
| 0007   | [Managed solutions only, no patches, upgrade import](0007-managed-solutions-upgrade-import.md)                                            | Accepted |
| 0008   | [Main solution plus per-feature developer solutions](0008-solution-layout-and-developer-solutions.md)                                     | Proposed |
| 0008   | [Main solution plus per-feature developer solutions](0008-solution-layout-and-developer-solutions.md)                                     | Proposed |
| 0009   | [Build and deploy before export](0009-build-and-deploy-before-export.md)                                                                  | Accepted |
| 0009   | [Build and deploy before export](0009-build-and-deploy-before-export.md)                                                                  | Accepted |
| 0010   | [Release branches and hotfix merge-back](0010-release-branches-and-hotfixes.md)                                                           | Accepted |
| 0010   | [Release branches and hotfix merge-back](0010-release-branches-and-hotfixes.md)                                                           | Accepted |
| 0011   | [Early-bound only, one generator core, metadata snapshot](0011-early-bound-generator-and-snapshot.md)                                     | Accepted |
| 0011   | [Early-bound only, one generator core, metadata snapshot](0011-early-bound-generator-and-snapshot.md)                                     | Accepted |
| 0012   | [Test stack and own Dataverse testing library](0012-test-stack-and-dataverse-testing-library.md)                                          | Accepted |
| 0012   | [Test stack and own Dataverse testing library](0012-test-stack-and-dataverse-testing-library.md)                                          | Accepted |
| 0013   | [Test platform: VSTest now, Microsoft Testing Platform after a spike](0013-test-platform-vstest-then-mtp.md)                              | Proposed |
| 0013   | [Test platform: VSTest now, Microsoft Testing Platform after a spike](0013-test-platform-vstest-then-mtp.md)                              | Proposed |
| 0014   | [Quality gates](0014-quality-gates.md)                                                                                                    | Accepted |
| 0014   | [Quality gates](0014-quality-gates.md)                                                                                                    | Accepted |
| 0015   | [Internationalization with keys everywhere](0015-i18n.md)                                                                                 | Accepted |
| 0015   | [Internationalization with keys everywhere](0015-i18n.md)                                                                                 | Accepted |
| 0016   | [Error keys and error types](0016-error-keys.md)                                                                                          | Accepted |
| 0016   | [Error keys and error types](0016-error-keys.md)                                                                                          | Accepted |
| 0017   | [Plug-in registration by attribute as single source](0017-plugin-attribute-registration.md)                                               | Accepted |
| 0017   | [Plug-in registration by attribute as single source](0017-plugin-attribute-registration.md)                                               | Accepted |
| 0018   | [Form-script runtime](0018-form-script-runtime.md)                                                                                        | Accepted |
| 0018   | [Form-script runtime](0018-form-script-runtime.md)                                                                                        | Accepted |
| 0019   | [Unified validation written in TypeScript, executed via Jint](0019-unified-validation-via-jint.md)                                        | Proposed |
| 0019   | [Unified validation written in TypeScript, executed via Jint](0019-unified-validation-via-jint.md)                                        | Proposed |
| 0020   | [MCP server](0020-mcp-server.md)                                                                                                          | Accepted |
| Number | Title                                                                                                                                     | Status   |
| ------ | ----------------------------------------------------------------------------------------------------------------------------------------- | -------- |
| 0020   | [MCP server](0020-mcp-server.md)                                                                                                          | Accepted |
| 0021   | [Authentication separated from tools](0021-authentication-separation.md)                                                                  | Accepted |
| 0021   | [Authentication separated from tools](0021-authentication-separation.md)                                                                  | Accepted |
| 0022   | [OpenTofu for infrastructure](0022-opentofu.md)                                                                                           | Accepted |
| 0022   | [OpenTofu for infrastructure](0022-opentofu.md)                                                                                           | Accepted |
| 0023   | [GitHub Actions only, logic in the task runner](0023-github-actions-task-runner.md)                                                       | Accepted |
| 0023   | [GitHub Actions only, logic in the task runner](0023-github-actions-task-runner.md)                                                       | Accepted |
| 0024   | [Project name, namespace and CLI name](0024-cli-name-and-trademark.md)                                                                    | Accepted |
| 0024   | [Project name, namespace and CLI name](0024-cli-name-and-trademark.md)                                                                    | Accepted |
| 0025   | [.NET 11 everywhere](0025-dotnet-11.md)                                                                                                   | Accepted |
| 0025   | [.NET 11 everywhere](0025-dotnet-11.md)                                                                                                   | Accepted |
| 0026   | [Configuration data in CMT format with deletion list](0026-cmt-format-and-deletion-list.md)                                               | Accepted |
| 0026   | [Configuration data in CMT format with deletion list](0026-cmt-format-and-deletion-list.md)                                               | Accepted |
| 0027   | [Orchestrator and worker-agent development model](0027-agent-development-model.md)                                                        | Accepted |
| 0027   | [Orchestrator and worker-agent development model](0027-agent-development-model.md)                                                        | Accepted |
| 0028   | [No pull requests for now](0028-no-pull-requests-for-now.md)                                                                              | Accepted |
| 0028   | [No pull requests for now](0028-no-pull-requests-for-now.md)                                                                              | Accepted |
| 0029   | [i18n runtime behaviour](0029-i18n-runtime-behaviour.md)                                                                                  | Accepted |
| 0029   | [i18n runtime behaviour](0029-i18n-runtime-behaviour.md)                                                                                  | Accepted |
| 0030   | [i18n generator](0030-i18n-generator.md)                                                                                                  | Accepted |
| 0030   | [i18n generator](0030-i18n-generator.md)                                                                                                  | Accepted |
| 0031   | [Metadata snapshot format and early-bound C# output](0031-metadata-snapshot-and-early-bound.md)                                           | Accepted |
| 0031   | [Metadata snapshot format and early-bound C# output](0031-metadata-snapshot-and-early-bound.md)                                           | Accepted |
| 0032   | [MSAL.NET only for authentication](0032-msal-only-authentication.md)                                                                      | Accepted |
| 0032   | [MSAL.NET only for authentication](0032-msal-only-authentication.md)                                                                      | Accepted |
| 0033   | [No ConfigureAwait in tool libraries](0033-no-configureawait-in-tools.md)                                                                 | Accepted |
| 0033   | [No ConfigureAwait in tool libraries](0033-no-configureawait-in-tools.md)                                                                 | Accepted |
| 0034   | [Analyzers and lint rules](0034-analyzers-and-lint-rules.md)                                                                              | Accepted |
| 0034   | [Analyzers and lint rules](0034-analyzers-and-lint-rules.md)                                                                              | Accepted |
| 0035   | [MCP defaults, metadata cache and schema resources](0035-mcp-defaults-and-metadata.md)                                                    | Accepted |
| 0036   | [Build-time tooling dependencies are dev-only](0036-build-time-tooling-dependencies.md)                                                   | Accepted |
| 0036   | [Build-time tooling dependencies are dev-only](0036-build-time-tooling-dependencies.md)                                                   | Accepted |
| 0037   | [Plug-in runtime and test library target frameworks](0037-plugin-runtime-and-test-library-tfms.md)                                        | Accepted |
| 0037   | [Plug-in runtime and test library target frameworks](0037-plugin-runtime-and-test-library-tfms.md)                                        | Accepted |
| 0038   | [Solution source normalization, versioning, pack mapping and zip reproducibility](0038-solution-source-normalization-and-pack-mapping.md) | Accepted |
| 0039   | [Early-bound TypeScript and form definitions](0039-early-bound-typescript-and-forms.md)                                                   | Accepted |
| 0040   | [Typed Web API client over a transport interface](0040-typed-web-api-client.md)                                                           | Accepted |
