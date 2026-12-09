# 21. Authentication separated from tools

- Status: Accepted
- Date: 2026-12-09

## Context

Tools should not know how credentials are obtained.

## Decision

- Authentication is a separate component with a provider list (interactive, device code, client credentials, managed identity, and more).
- Tools receive an authenticated client or token source, never credentials.
- Hosted scenarios use app-only or managed identity; on-behalf-of is a later option.

## Consequences

- Easy to add providers; secrets stay out of tools and logs.

## Revisit when

- On-behalf-of becomes required.
