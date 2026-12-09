# 11. Early-bound only, one generator core, metadata snapshot

- Status: Accepted
- Date: 2026-12-09

## Context

Late-bound code is error-prone; several generators would drift apart.

## Decision

- Application code uses early-bound types only.
- One .NET generator core produces all generated output; a small Node extractor (TypeScript compiler API) feeds the validation contract into it.
- Generation reads a metadata snapshot, not a live environment: JSON, one file per table plus option sets and custom APIs, configured through a repo-level config file.
- Binary mapping for file and image data is supported.
- Generated code is MIT licensed and marked as generated.

## Consequences

- Generation is offline, deterministic and testable.
- The snapshot format is a public contract and needs versioning.

## Revisit when

- The snapshot becomes too large for the repository.
- A second language target needs generated output.
