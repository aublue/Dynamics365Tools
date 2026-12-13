<!-- SPDX-License-Identifier: MIT -->

# Solutions and Dev environment

Area rules for `solutions/` and for every change you make in the Dev environment. The project rules in
`../AGENTS.md` apply first.

## Layout

- `Main/` is the unpacked, normalized source of the main solution (managed and unmanaged parts). The pipelines pack
  it with the built plug-in assembly and web resources; binaries are never committed.
- `settings/` is reserved for deployment settings files (environment variable values, connection references); no
  secrets and no environment URLs of people.
- Each feature is built in its own unmanaged developer solution in Dev, named `<prefix>_dev_<branch>`. Never add
  components to another developer's solution, never "publish all" in the shared Dev environment.

## Dev loop

```bash
dotnet tool run dvt -- auth whoami dev                       # the profile points at Dev
dotnet tool run dvt -- lock status                           # who holds the deployment lock
dotnet tool run dvt -- solution deploy solutions/<developer solution> --plugin-assembly Acme.Plugins=backend/Plugins/bin/Release/net462/Acme.Plugins.dll --webresources frontend/dist/Main/WebResources
dotnet tool run dvt -- solution export <developer solution> --out solutions/<developer solution> --plugin-assembly Acme.Plugins=backend/Plugins/bin/Release/net462/Acme.Plugins.dll --webresources frontend/dist/Main/WebResources --source backend --source frontend
dotnet tool run dvt -- env diff --solution-folder solutions/<developer solution> --manifest backend/Plugins/registration.json --plugin-assembly Acme.Plugins=backend/Plugins/bin/Release/net462/Acme.Plugins.dll --webresources frontend/dist/Main/WebResources
dotnet tool run dvt -- solution normalize solutions/Main --check
```

1. **Build and deploy before you export.** The export refuses build outputs older than their sources, and exported
   binaries must equal the build byte for byte.
2. Deployments to Dev (`dvt solution deploy`, `dvt push web`, `dvt push plugin`, `dvt data import --apply`) take the
   deployment lock. Set `DVT_LOCK_OWNER` to a name without personal data. Never release someone else's lock unless
   they agreed (`dvt lock release --confirm <owner>`).
3. **Export right after every change** in Dev (maker portal or MCP customizing tools), then review the diff of the
   unpacked XML like code and commit it with the code change.
4. Bring the components of your developer solution into `Main/` as a reviewed source change; keep
   `dotnet tool run dvt -- solution normalize solutions/Main --check` green.
5. Before you finish: `dvt env diff` reports no difference between Dev and the repository.

## Rules

- `dvt` refuses writes to profiles that are not of type `dev`; never work around that guard.
- Never edit unpacked XML to change a customization; change Dev and export. Formatting only through
  `dotnet tool run dvt -- solution normalize solutions/Main`.
- Never commit solution zips or a solution version; versions come from `release.yml`
  (`dvt solution version --set`) only.
- Security roles and field security profiles are solution components. Assigning them to users or teams is not, and
  never happens through a solution.
- Use environment variables and connection references instead of environment-specific values.
- Offline checks of customizations: `dotnet tool run dvt -- solution view solutions/Main --table <table>` and
  `dotnet tool run dvt -- solution ribbon solutions/Main --table <table> --check`.
