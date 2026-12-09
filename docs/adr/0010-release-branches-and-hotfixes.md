# 10. Release branches and hotfix merge-back

- Status: Accepted
- Date: 2026-12-09

## Context

Production must be patchable without shipping unreleased work from main.

## Decision

- Only the current production line is supported: one active release/x.y branch.
- Hotfixes are made only on that release branch, in a short-lived hotfix environment built from it, never in shared Dev.
- Every hotfix is merged back to main; it is not done until then.
- Development continues only on main and its feature branches.

## Consequences

- Older lines get no fixes.
- The merge-back step is checked by the pipeline.

## Revisit when

- Customers need more than one supported line.
- Hotfix volume makes merge-back painful.
