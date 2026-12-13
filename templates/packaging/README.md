<!-- SPDX-License-Identifier: MIT -->

# D365Tools.Templates

`dotnet new` template for a Dataverse project. License: MIT.

```bash
dotnet new install D365Tools.Templates
dotnet new dataverse-project -o Contoso.Crm
cd Contoso.Crm
dotnet tool restore && npm install
npm run gen:check && dotnet test backend/Plugins.Tests && npm test --workspaces
```

The project contains a signed `net462` plug-in assembly with unit tests, form scripts and the unified validation
rules (`frontend`), a PCF control (`pcf`), translations, early-bound metadata snapshots, configuration data and the
GitHub Actions pipelines `ci.yml` and `release.yml`. It references the runtime as packages:

- NuGet: `D365Tools.Runtime.Plugins` (source package, compiled into the plug-in assembly), `D365Tools.Analyzers`,
  `D365Tools.Testing`, `D365Tools.Testing.Data`; versions in `Directory.Packages.props`.
- npm: `@d365tools/*` runtime and testing packages in `frontend/package.json` and `pcf/package.json`.
- .NET tools: `dvt` (`d365tools.cli`), `d365tools-mcp` (`d365tools.mcp.host`) and `pac` in `.config/dotnet-tools.json`.

After the first restore, commit the generated `packages.lock.json` files and `package-lock.json`. Replace the public
template key `backend/Plugins/template.snk` with your own (see `backend/README.md`). The sample names (`Acme`,
publisher prefix `acme`) are kept as they are; rename them together with the metadata snapshots.

## How this package is built

This folder holds the package project and `overlay/`, the files only a standalone project needs (`Directory.*.props`,
root `package.json`, `.gitignore`). `npm run pack:all` stages `templates/dataverse-project` with every
`<!-- @pack-replace ... --> ... <!-- @pack-end -->` block swapped for its package references, `*` versions pinned and
the repository root files it needs copied in, then packs this project. See docs/adr/0051.
