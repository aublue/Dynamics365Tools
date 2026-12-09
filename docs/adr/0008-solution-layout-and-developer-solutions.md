# 8. Main solution plus per-feature developer solutions

- Status: Proposed
- Date: 2026-12-09

## Context

Several developers share one Dev environment. Isolating work per feature avoids overwriting each other, but the changes must be merged back into one main solution.

## Decision

- One main solution holds the product; the structure allows more than one.
- Each feature gets its own unmanaged developer solution named <prefix>_dev_<branch-slug>, deleted after merge.
- Work happens only in the own developer solution; Dev deployments are guarded by a lock.
- Developer solutions are merged into the main solution by the pipeline from the repository; the merge tooling is built only after a spike evaluates the options (source-level merge versus component-level reconciliation).
- Until the spike concludes, merging is done in the repository by reviewing unpacked source.

## Consequences

- The status stays Proposed until the spike picks a method.
- Conflicts on shared components (forms, option sets) need explicit rules.

## Revisit when

- The merge spike finishes.
- More than one main solution becomes necessary.
