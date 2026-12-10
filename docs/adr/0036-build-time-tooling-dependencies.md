# 36. Build-time tooling dependencies are dev-only

- Status: Accepted
- Date: 2026-12-10

## Context

The license check assigns every npm dependency to an area from the folder of the workspace that depends on it. Workspaces under `src/runtime` count as MIT parts, so their dependencies must have licenses that are allowed there. The package `@d365tools/webresource-build` lives in that folder, but it is build tooling: webpack, browserslist, caniuse-lite and similar packages run only while a web resource is built and are never part of the produced files. Treating them as shipped would block data licenses such as CC-BY-4.0 (caniuse-lite) in the MIT area without any legal need.

## Decision

- `license-matrix.yml` has a `buildTooling` list of npm workspace names. The production dependencies of these workspaces, including transitive ones, count as dev-only.
- CC-BY-4.0 stays disallowed in the MIT area. A normal runtime workspace that depends on such a package still fails the check.
- A workspace is only added to the list if none of its dependencies end up in what it produces.

## Consequences

- Build tooling can use webpack and its dependency tree without widening the MIT license rules.
- Dev-only packages are not listed in the third-party notices; a build tool that bundles dependency code into its output must not be listed.

## Revisit when

- A build tool starts embedding third-party code in the files it produces.
