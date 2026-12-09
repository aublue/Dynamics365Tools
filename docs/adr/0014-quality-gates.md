# 14. Quality gates

- Status: Accepted
- Date: 2026-12-09

## Context

Quality must be enforced mechanically, not by convention.

## Decision

- Line coverage of at least 90 percent per project or package; thin entry points are excluded by path pattern.
- Mutation testing with Stryker on changed files.
- Cyclomatic complexity limit of 8 (analyzer rule CA1502).
- Analyzers at latest-recommended level plus security rules; nullable enabled; ESLint and Prettier for TypeScript.
- Vulnerable dependencies, secrets (gitleaks) and license or SPDX violations fail the build.
- Release artifacts are kept permanently, CI artifacts 30 days, and a backup is taken before Production deployment.

## Consequences

- Gates may slow small changes; exclusions must be explicit and reviewed.

## Revisit when

- Gate thresholds cause more noise than value.
- Mutation runs become too slow.
