# 17. Plug-in registration by attribute as single source

- Status: Accepted
- Date: 2026-12-09

## Context

Step, image and filter registration scattered over portal, files and code drifts.

## Decision

- A registration attribute on the plug-in class is the only source of truth.
- A source generator emits the execution-context check from it.
- The CLI reads attributes from the built assembly and writes a registration file; registration happens directly only in Dev and reaches Test and Prod only through the managed solution.
- Plug-in runtime code is compiled into each plug-in project through shared project items.

## Consequences

- No separate registration files to maintain by hand.
- Shared items avoid assembly merging in the sandbox.

## Revisit when

- Plug-in packages with dependencies make a separate runtime assembly practical.
