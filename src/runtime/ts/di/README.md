# @d365tools/di

Tiny dependency-injection container for form scripts and PCF controls. Classes declare their dependencies in a static `inject` list of tokens, which the type checker matches against the constructor; the container resolves them as singletons or transients and orders handlers by their declared dependencies.

License: MIT. Published from `npm run pack:all` (ADR 0051); inside the Dynamics365Tools repository the workspace resolves to its TypeScript sources.
