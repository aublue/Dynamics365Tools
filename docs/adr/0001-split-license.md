# 1. Split license: MIT for libraries, AGPL for tools

- Status: Accepted
- Date: 2026-12-09

## Context

The repository ships two kinds of artifacts: code that consumers embed in their own solutions (runtime libraries, testing library, templates, generated code) and standalone tools. Embedded code must be usable without license friction. The project is public open source; package publication is planned for a late phase.

## Decision

- MIT applies to runtime libraries, the Dataverse testing library, templates and all generated code.
- AGPL applies to the standalone tools (CLI, generators, MCP server, repo checks).
- License matrix rule: a third-party dependency is allowed if its license is compatible with the part of the repository where it is used and its conditions can be met (attribution, notices, source offer).
- Every source file carries an SPDX header; a repo-owned SPDX check enforces it, and an SBOM is produced with CycloneDX.
- Clean-room rule: no code, tests or documentation text from other products is copied, even from open source; APIs are designed from our own requirements.
- Packages are published no earlier than the release phase.

## Consequences

- Consumers of libraries and generated code carry no copyleft obligations.
- Tool contributions must stay AGPL-compatible; dependency review is part of every new dependency.
- An attribution report must be kept current.

## Revisit when

- A dependency is needed whose license fits only one part of the split.
- Legal review or a contributor agreement changes the picture.
- Packages are about to be published.
