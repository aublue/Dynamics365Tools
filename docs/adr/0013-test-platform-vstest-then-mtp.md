# 13. Test platform: VSTest now, Microsoft Testing Platform after a spike

- Status: Proposed
- Date: 2026-12-09

## Context

Coverage and mutation tooling support differs between VSTest and Microsoft Testing Platform (MTP).

## Decision

- Use MSTest in VSTest mode with the coverlet collector for coverage.
- Evaluate MTP in a spike; switch only if coverage, Stryker and CI reporting work equally well.
- Stryker.NET runs against net11.0 only.

## Consequences

- Stable tooling now, possible migration later.

## Revisit when

- The spike shows MTP is fully supported by the coverage and mutation tools.
