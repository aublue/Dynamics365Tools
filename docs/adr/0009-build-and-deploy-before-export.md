# 9. Build and deploy before export

- Status: Accepted
- Date: 2026-12-09

## Context

Exports taken from an environment that lacks the current code (plug-ins, web resources) produce solutions that disagree with the repository.

## Decision

- Before exporting a developer solution, the current code is built and deployed to Dev.
- The export is then unpacked, normalized and committed together with the code change.
- The environment-versus-repository diff must be clean when the task ends.

## Consequences

- Exports are reproducible and consistent with source.
- Developers need a fast build-and-deploy command.

## Revisit when

- Deployment to Dev becomes too slow to run before every export.
