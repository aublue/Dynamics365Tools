# 51. Packaging: NuGet, npm, .NET tools and the dotnet new template

- Status: Accepted
- Date: 2026-12-10

## Context

Projects are meant to start from a `dotnet new` template and consume the runtime and testing libraries as NuGet and
npm packages, and the tools (`dvt`, the MCP servers) as .NET tools. Inside this repository the template builds against
the sources: its projects use relative `ProjectReference`s and imports of `.projitems`, its npm workspaces resolve
`@d365tools/*` to TypeScript sources, and it relies on the repository's root files (`Directory.*.props`,
`tsconfig.base.json`, `global.json`). A project created from the template has none of these. A signed `net462` plug-in
assembly must stay a single assembly ([ADR 0037](0037-plugin-runtime-and-test-library-tfms.md)), which left open how the
error and translation runtime reach plug-ins outside the repository.

## Decision

- **One version, one place.** `<VersionPrefix>` in `Directory.Build.props` (SemVer) versions every NuGet package, every
  npm package and the template package. `npm run pack:all` stamps it into the npm manifests and the template; the
  in-repository `package.json` files keep `0.0.0` and `*` ranges between workspaces.
- **Projects opt in to packing** (`IsPackable` is false by default). `Directory.Build.targets` packs the project's
  `README.md` and fails the pack unless `PackageLicenseExpression` matches the folder: `MIT` for `src/runtime`,
  `src/testing` and `templates`, `AGPL-3.0-only` otherwise.
- **NuGet packages:** `D365Tools.Runtime.I18n`, `.Runtime.Errors`, `.Runtime.Validation`, `D365Tools.Testing`,
  `.Testing.Data` (libraries, `net462;net11.0`, MIT); `D365Tools.Analyzers` (analyzer-only, MIT);
  `D365Tools.Cli` (tool `dvt`), `D365Tools.Mcp.Host` (tool `d365tools-mcp`), `D365Tools.Mcp.Http` (tool
  `d365tools-mcp-http`, needs the ASP.NET Core runtime) as .NET tools under AGPL-3.0-only.
- **The plug-in runtime is a source package.** `D365Tools.Runtime.Plugins` ships C# sources and a `build/` targets file
  instead of an assembly. On .NET Framework the targets compile the plug-in runtime, the error and translation runtime
  and the compiler-attribute polyfills into the plug-in, so the signed assembly references nothing but the plug-in SDK.
  On other frameworks (the unit-test flavour of a plug-in project) only the plug-in runtime is compiled in and
  `D365Tools.Runtime.Errors` comes as a package dependency, so tests and the testing library share one set of error
  types. The assets are in `build/`, not `buildTransitive/`, so a test project that references a plug-in project does
  not compile the sources a second time. This answers the revisit point of ADR 0037: Errors and I18n are now offered
  as sources for single-assembly plug-ins. The thin `D365Tools.Runtime.Plugins` project compiles exactly that layout
  in CI.
- **npm packages:** every non-private workspace below `src/runtime/ts` and `src/testing/ts` (MIT). They are compiled
  in one TypeScript program (cross-package imports stay bare specifiers, `.ts` import extensions are rewritten) into
  `dist` with declarations; the published manifest maps each source export to `{ types, default }` in `dist`, pins the
  own dependencies to the version, drops scripts and devDependencies, lists `files: ["dist"]` and sets
  `publishConfig: { access: "public", provenance: true }`. The rewrite happens in a staging folder at pack time, so
  workspaces keep resolving to sources and need no build step. The packages ship ES2022 JavaScript; the validation
  bundle configuration therefore lowers `.js` modules to its ES2017 target as well as `.ts` ones, which gives the
  same bundle as building from sources.
- **Template package `D365Tools.Templates`** (`dotnet new dataverse-project`, MIT, `copyOnly`, no symbol
  replacement). `pack:all` stages the template's git-known files and transforms them:
  - Blocks marked `<!-- @pack-replace ... -->` / `<!-- @pack-end -->` swap repository references for the package
    references written in the comment. Unbalanced markers fail the pack.
  - References to repository root files (`tsconfig.base.json`, `global.json`, `nuget.config`, `.editorconfig`) point
    at copies in the template root; `$schema` lines that point into the repository are dropped (the JSON schemas are
    not part of the MIT template); `*` ranges are pinned (own packages to the version, tools to the repository's
    root devDependencies); `dvt` in `.config/dotnet-tools.json` is pinned to the version.
  - Any remaining relative path that leaves the template root fails the pack (Markdown prose excepted).
  - `templates/packaging/overlay/` adds what only a standalone project needs: `Directory.Build.props/.targets`,
    `Directory.Packages.props` (versions from the repository's central file through `{{nuget:Id}}` placeholders),
    a root `package.json` with the workspaces and scripts the pipelines call, and `.gitignore`.
  - The template got a local `vitest.shared.ts` and `tsconfig.json`, and its validation vectors moved from
    `tests/validation-vectors` into `frontend/test/vectors`, so the template's own tests run standalone; the .NET
    parity tests read them from there.
- **`npm run pack:all`** writes every `.nupkg` and `.tgz` to `artifacts/packages` (gitignored) and a CycloneDX SBOM per
  package to `artifacts/packages/sbom` (the existing CycloneDX tools: `dotnet-CycloneDX` per project, `cyclonedx-npm`
  per workspace). It publishes nothing.
- **`npm run pack:smoke`** runs `pack:all`, installs the template into a private template hive, creates a project in a
  temporary folder outside the repository and, with a local NuGet feed (package source mapping: `D365Tools.*` only
  from the feed), the user's NuGet folder as read-only fallback, a private package folder and .NET CLI home (the tool resolver cache would otherwise
  remember the removed folder) and local npm tarballs
  (`file:` specs and `overrides`; the `@d365tools` scope points at an unreachable registry), runs `npm install
--prefer-offline`, `dotnet tool restore`, `gen:check`, the plug-in build and tests, the registration manifest check,
  `typecheck`, the TypeScript tests and the web resource and PCF builds. It needs no network when the public packages
  are cached. It takes about a minute plus restore time, so it is not part of `check:full`; the nightly workflow runs it.
- **Reproducibility:** packs run with `ContinuousIntegrationBuild=true` (deterministic paths, locked restore). The
  SDK's built-in Source Link stays on: it only reads the local git metadata (commit and remote) and needs no network.

## Consequences

- The template in the repository keeps building, testing and generating against sources; the packed template is
  checked end to end by `pack:smoke`.
- A new reference from the template to repository files must either be a `@pack-replace` block, a root file copy or
  part of the overlay; otherwise the pack fails.
- Consumers of the source package need `Nullable` enabled and `LangVersion` latest; they can switch off the bundled
  polyfills with `D365ToolsRuntimePolyfills=false`.
- Projects created from the template start without lock files; the first restore writes them and they are committed.

## Revisit when

- The packages are published: registry accounts, the `repository` field (npm provenance requires it), signing of the
  NuGet packages and a release workflow that publishes the contents of `artifacts/packages`.
- Byte-identical packages are required: the zip timestamps of `.nupkg` files still follow the file times.
- The template should rename the sample (`Acme`, prefix `acme`) through `dotnet new` symbols.
- The JSON schemas get a published URL, so the template can keep its `$schema` references.
