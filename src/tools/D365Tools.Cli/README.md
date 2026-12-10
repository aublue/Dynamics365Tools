# D365Tools.Cli (`dvt`)

The command line of the D365Tools tools. License: AGPL-3.0-only. Target framework: `net11.0`. Packable as a
.NET tool with the command name `dvt`.

> **Live behaviour unverified.** `auth login` and `auth whoami` are unit-tested with substitutes only; no
> sign-in against a real tenant or Dataverse environment has been done.

## Commands

```text
dvt auth profile list
dvt auth profile show <name>
dvt auth profile add <name> --url <https-url> --kind <kind> [--type dev|build|test|prod] [--tenant-id ..]
                     [--client-id ..] [--certificate-thumbprint ..] [--certificate-path ..] [--username ..]
                     [--secret-reference env:NAME|keyring:NAME] [--token-file ..] [--force]
dvt auth profile remove <name>
dvt auth login <profile>        sign in and cache the token
dvt auth whoami <profile>       WhoAmI through the connection (read-only)
dvt gen [--check] [--root <dir>] [--config <file>]...
dvt solution normalize <folder> [--check]       preliminary, see D365Tools.Solutions
dvt solution version <folder> --set x.y.z.w | --bump major|minor|build|revision
dvt solution mapping <out-file> --solution-folder <dir> [--plugin-assembly name=path]... [--webresources <dir>]
dvt solution normalize-zip <zip> [--check]
dvt plugin manifest <assembly> [--out <file>] [--check]
```

`plugin manifest` reads the registration attributes (`[PluginStep]`, `[PluginImage]`, `[CustomApi]` and its
parameters) of a compiled plug-in assembly through a metadata-only load context, so no plug-in code runs, and
writes the registration manifest (`schemas/plugin-registration.schema.json`, ADR 0041). Without `--out` the
manifest goes to standard output. With `--check` the `--out` file is compared instead of written: exit code 0 when
it is up to date, 1 when it differs or is missing. Registering the manifest in Dataverse is not part of `dvt` yet.

Global options: `--json`, `--verbose`, `--no-color` (also `NO_COLOR`). Profiles never contain secrets; a secret
is only given as a reference.

## Output

Successful state-changing commands print nothing. With `--json` every command writes one JSON line to standard
output (camelCase, no null properties); errors go to standard error as `{"error":{"key","message","exitCode"}}`.
Diagnostics (`--verbose`, warnings, the device code prompt) always go to standard error.

## Exit codes

| Code | Meaning                                                                                        |
| ---- | ---------------------------------------------------------------------------------------------- |
| 0    | Success                                                                                        |
| 1    | Operational error (missing profile, connection failure, generator findings, outdated manifest) |
| 2    | Usage error (invalid command line, plain secret instead of a reference)                        |
| 3    | Authentication error (sign-in, secret, certificate, token file, token cache)                   |
| 4    | Guard refused the operation (for example a write to a production environment)                  |

Errors are printed as `error <key>: <English text>`; texts come from the embedded catalog and never contain
tokens or secrets.
