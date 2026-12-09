# 4. Linux first, no Windows runner

- Status: Accepted
- Date: 2026-12-09

## Context

Development and CI run on Linux. Plug-in assemblies must target net462 for Dataverse sandboxing, but that does not require Windows.

## Decision

- All tooling, scripts and CI run on Linux; Windows and macOS are best effort.
- No Windows CI runner; net462 projects are only built (via reference assemblies), not executed, in CI.
- Tests for plug-in logic run against net11.0 where possible.

## Consequences

- Anything that needs Windows-only tools (some pac features) must be wrapped or replaced.
- Runtime behavior on .NET Framework is verified indirectly.

## Revisit when

- A defect appears that only reproduces on .NET Framework.
- Required tooling becomes Windows-only.
