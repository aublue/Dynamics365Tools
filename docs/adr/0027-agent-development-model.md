# 27. Orchestrator and worker-agent development model

- Status: Accepted
- Date: 2026-12-09

## Context

Work is split into packages carried out by AI worker agents under a coordinating agent.

## Decision

- The orchestrator plans, assigns and reviews; it does not implement.
- Each worker uses its own local branch named agent/<package> in a separate worktree; these branches are never pushed.
- Work is committed with Conventional Commits; the orchestrator reviews and merges to main.
- Decisions made while the owner is unavailable are recorded as ADRs.

## Consequences

- Clear ownership and reviewable units.
- Merge conflicts are resolved by the orchestrator.

## Revisit when

- Humans join and need a normal contribution flow.
