# 19. Unified validation written in TypeScript, executed via Jint

- Status: Superseded by [ADR 42](0042-unified-validation-runtime.md)
- Date: 2026-12-09

## Context

The same validation should run in the browser and on the server without two implementations.

## Decision

- Rules are written once in TypeScript; a Node extractor produces the validation contract.
- The server executes them with Jint, passing data as JSON.
- Limits: 2 s, 1 million statements, recursion depth 64, 32 MB memory. Spike budget: cold at most 500 ms, warm at most 20 ms.
- A Validate custom API is added in a later phase.
- Plan B if the spike fails: declarative rules interpreted by both sides.

## Consequences

- Status stays Proposed until the spike meets the budgets.
- Plan B limits expressiveness.

## Revisit when

- The spike passes or fails its budgets.
- Jint's supported language level blocks needed features.
