# 28. No pull requests for now

- Status: Accepted
- Date: 2026-12-09

## Context

The repository is local and single-owner for now; pull requests add overhead without a remote reviewer.

## Decision

- Work happens on a feature branch, is reviewed, and is merged into main locally.
- Pull requests are introduced when the repository is published or has several human contributors.
- Direct commits to main stay forbidden.

## Consequences

- Review is recorded in commit history only.

## Revisit when

- The repository is pushed to a public host.
- A second human contributor joins.
