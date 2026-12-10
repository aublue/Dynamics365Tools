# 26. Configuration data in CMT format with deletion list

- Status: Accepted
- Refined by: [ADR 50](0050-configuration-data-tool-cmt-compatible.md)
- Date: 2026-12-09

## Context

Reference and configuration data must be versioned and deployed like code.

## Decision

- A generic tool handles the Configuration Migration Tool format.
- Deletions are expressed in a versioned deletion list (table plus GUID); where possible records are deactivated instead of deleted.
- Data in the repository is invented or anonymized, never production data.

## Consequences

- Data deployment is repeatable and reviewable.

## Revisit when

- The format no longer meets needs or is deprecated.
