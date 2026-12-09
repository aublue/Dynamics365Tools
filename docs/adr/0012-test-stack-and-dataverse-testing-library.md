# 12. Test stack and own Dataverse testing library

- Status: Accepted
- Date: 2026-12-09

## Context

Plug-ins, custom APIs and scripts need fast tests without a live environment.

## Decision

- C#: MSTest with NSubstitute; TypeScript: Vitest with jsdom; mutation testing with Stryker.NET and StrykerJS.
- An own Dataverse testing library (in-memory fake of the organization service and execution context) is built from our requirements under the clean-room rule and is MIT licensed.
- UI tests are deferred; a Playwright library on top of Vitest may follow.

## Consequences

- Tests run offline and quickly.
- The fake must be kept faithful to real behavior; contract tests against a real environment follow once one exists.

## Revisit when

- The fake diverges from real behavior in ways that matter.
- UI regression risk justifies browser tests.
