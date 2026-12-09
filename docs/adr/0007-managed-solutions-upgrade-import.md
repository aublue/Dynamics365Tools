# 7. Managed solutions only, no patches, upgrade import

- Status: Accepted
- Date: 2026-12-09

## Context

Unmanaged solutions and patches in target environments create unmanaged layers and make component deletion unreliable.

## Decision

- Only managed solutions are transported; unmanaged import is allowed in Dev only.
- Exports are unpacked with both managed and unmanaged parts so the managed solution can be rebuilt from source.
- The managed solution is built in the pipeline from source; Test and Prod receive the same artifact.
- Default import mode is upgrade, so deleted components are removed in targets; deviations need a reason.
- No patch solutions and no clone-as-patch; the full solution is always built and shipped.
- No direct customization in Test or Prod; unmanaged layers there are defects.

## Consequences

- Larger imports than patches, but deterministic results.
- Deletions require upgrade semantics and, for data, the deletion list (see the CMT ADR).

## Revisit when

- Import time becomes prohibitive for very large solutions.
- Microsoft changes upgrade semantics.
