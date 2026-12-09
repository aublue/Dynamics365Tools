# 16. Error keys and error types

- Status: Accepted
- Date: 2026-12-09

## Context

Errors shown to users must be localizable and distinguishable by type.

## Decision

- Every error carries a key and an error type; only end-user messages are translated.
- Programming errors (argument and invariant violations) are exempt and stay English.
- Keys follow the same hierarchy and checks as other i18n keys.

## Consequences

- Consistent error handling across backend and frontend.
- Log messages and user messages are separate.

## Revisit when

- The error taxonomy proves too coarse or too fine.
