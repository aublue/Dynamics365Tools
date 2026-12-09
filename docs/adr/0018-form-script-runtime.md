# 18. Form-script runtime

- Status: Accepted
- Date: 2026-12-09

## Context

Form scripts need dependency injection, localization and validation without heavy bundles.

## Decision

- One entry point per form, delivered as one web resource per form.
- Dependencies are injected via tokens with a static inject mechanism.
- The runtime is bundled into each entry; a configuration switch can move to a shared core bundle.
- Size budget: 40 KB minified per entry.
- Only model-driven apps are in scope; the first component is a virtual React field control.

## Consequences

- Duplicated runtime bytes per form in exchange for no load-order issues.
- The budget is checked in CI.

## Revisit when

- The budget is regularly exceeded.
- Many forms make duplication costly, which favors the shared bundle.
