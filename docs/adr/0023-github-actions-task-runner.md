# 23. GitHub Actions only, logic in the task runner

- Status: Accepted
- Date: 2026-12-09

## Context

Pipeline logic in YAML is hard to test and ties the project to a vendor.

## Decision

- GitHub Actions is the only CI system; actions are pinned by commit SHA and CI uses npm ci.
- Workflows only call task-runner commands or the CLI; all logic lives in tested code.
- The task runner is npm scripts in the root package plus Node TypeScript scripts; logic sits in a tested repo-checks package; Dataverse commands delegate to the CLI.
- npm workspaces are used; local tools come from a tool manifest and git hooks chain existing hooks.

## Consequences

- Pipelines can be reproduced locally.
- Node with type stripping is a build prerequisite.

## Revisit when

- A second CI system is required.
- Script complexity warrants a different runner.
