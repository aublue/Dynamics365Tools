# 20. MCP server

- Status: Accepted
- Date: 2026-12-09

## Context

AI assistants need a safe way to inspect and work with Dataverse metadata and data.

## Decision

- Transport: stdio first; hosted HTTP later.
- Read-only by default; write operations require explicit opt-in and safeguards (confirmation, limits, audit).
- No per-entity tools; generic tools plus the schema exposed as a resource.
- Built on the official MCP C# SDK.

## Consequences

- Small tool surface that does not grow with the data model.
- Hosting needs the authentication ADR.

## Revisit when

- Clients cannot use schema resources effectively.
- The hosted scenario starts.
