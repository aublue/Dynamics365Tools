# 3. Repository is the single source of truth

- Status: Accepted
- Date: 2026-12-09

## Context

Dataverse environments drift when changes exist only in an environment. Rebuildability and reviewability require everything to live in version control.

## Decision

- Nothing exists only in an environment; what is not in the repository is considered absent.
- Every change arrives on a feature branch and is reviewed before merging to main; no direct commits to main or release branches.
- Maker-portal changes are allowed only in a developer solution in Dev and are exported, unpacked and committed immediately.
- Any environment must be rebuildable from the repository at any time.
- Target environments only receive artifacts the pipeline built from a commit; never export from one environment and import into another.
- The shared Dev environment is never reset, and one developer never changes another developer's solution.

## Consequences

- A diff command (environment versus repository) is needed to prove a task leaves no drift.
- Some convenience of quick portal edits is lost.

## Revisit when

- Drift checks prove too slow or noisy to be practical.
- A component type cannot be represented in source form.
