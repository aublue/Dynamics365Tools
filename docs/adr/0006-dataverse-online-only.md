# 6. Dataverse Online only

- Status: Accepted
- Date: 2026-12-09

## Context

On-premises Dynamics 365 has a different SDK surface, authentication and lifecycle.

## Decision

- Only Dataverse Online is supported.
- Target picture: shared Dev, Build/Validation, Test and Prod; until environments exist everything runs against fakes and fixtures.

## Consequences

- Simpler authentication and API surface; no on-premises code paths.
- Environment-dependent behavior is isolated behind interfaces so fakes can stand in.

## Revisit when

- A concrete need for on-premises support appears.
