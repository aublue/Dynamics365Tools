# 33. No ConfigureAwait in tool libraries

- Status: Accepted
- Date: 2026-12-10

## Context

`ConfigureAwait(false)` protects libraries that may be called from a thread with a synchronization context (UI frameworks, classic ASP.NET). The tool libraries (connection, generators, command line, MCP server) run only inside the `dvt` command line and the MCP server host, which are console and generic-host applications without a synchronization context. There the call changes nothing and only adds noise to every `await`.

## Decision

- Code under `src/tools` omits `ConfigureAwait`. The tool libraries are not intended to be referenced from UI or other context-bound hosts.
- Runtime libraries that ship under MIT (`src/runtime`, `src/testing`) may be used by consumers in any host and may decide differently, for example by using `ConfigureAwait(false)`.
- Plug-in code is out of scope: it runs synchronously in the Dataverse sandbox.

## Consequences

- Simpler async code in the tools; the analyzer rule CA2007 stays off for them.
- A tool library that is reused in a context-bound host has to be reviewed first, or the call has to be added there.

## Revisit when

- A tool library is packaged for use by third-party hosts.
