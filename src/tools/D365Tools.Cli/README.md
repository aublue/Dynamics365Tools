# D365Tools.Cli (`dvt`)

The command line of the D365Tools tools. License: AGPL-3.0-only. Target framework: `net11.0`. Packable as a
.NET tool with the command name `dvt`.

> **Live verification.** Verified by hand against Dynamics 365 CE 9.1 on-premises with Windows authentication:
> `auth profile add --kind windows`, `auth whoami`, `data export` and `data diff`. **Not** verified live yet:
> `auth login` and every OAuth kind against Dataverse online, `push`, `solution deploy` with a lock in a pipeline and
> `data import --apply`. The rest is unit-tested with substitutes.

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
dvt solution ribbon <folder> --table <name> [--set <RibbonDiffXml file> [--check]]
dvt solution view <folder> --table <name> [--view <id or name>]
dvt solution form <folder> --table <name> [--form <id or name>]
dvt plugin manifest <assembly> [--out <file>] [--check]
dvt solution export <solution> --out <folder> [--plugin-assembly name=path]... [--webresources <dir>]
                    [--source <dir>]... [--profile dev] [--allow-non-dev]
dvt solution deploy <folder> [--plugin-assembly name=path]... [--webresources <dir>] [--profile dev] [lock options]
dvt solution deploy <managed zip> --environment-url <url> --tenant <id> --client-id <id> --federated-token-file <path>
                    [--stage-and-upgrade]
dvt push web --webresources <dir> [--dry-run] [--profile dev] [lock options]
dvt push plugin --manifest <file> --assembly <dll> [--apply] [--profile dev] [lock options]
dvt env diff --solution-folder <dir> [--manifest <file>]... [--plugin-assembly name=path]... [--webresources <dir>]
             [--profile dev] [--allow-non-dev]
dvt lock status [--profile dev] [--lock-variable <name>]
dvt lock release --confirm <owner> [--profile dev] [--lock-variable <name>]
dvt data export [--data configdata] [--schema <file>] [--deletions <file>] [--profile dev] [--allow-non-dev]
dvt data import [--data <folder|zip>] [--schema <file>] [--deletions <file>] [--apply] [--batch-size 200]
                [--profile dev] [lock options]
dvt data import [data options] [--apply] [--batch-size 200] --environment-url <url> --tenant <id> --client-id <id>
                --federated-token-file <path>
dvt data diff [data options] [--profile dev] [--allow-non-dev] [pipeline options]
dvt data convert [--data <folder|zip>] [--schema <file>] --out <folder|zip>
```

Lock options: `--lock-owner <name>` (default `DVT_LOCK_OWNER`), `--lock-minutes <n>` (default 15),
`--lock-variable <schema name>` (default `dvt_DeploymentLock`).

The ALM commands (ADR 0046) work against the shared Dev environment. `solution deploy`, `push` and `lock` refuse every
profile that is not of type `dev` (exit code 4); `solution export` and `env diff` only read and accept other types with
`--allow-non-dev`. `solution export` first checks that the build outputs exist and are newer than the `--source`
folders, exports the unmanaged and managed solution, unpacks, normalizes, removes binaries the pack mapping replaces
(they must equal the build output) and updates the folder, printing the added, changed and removed files.
`solution deploy` packs the unmanaged solution with the build outputs and imports it while holding the deployment
lock. With `--environment-url` it runs in pipeline mode instead: it imports a managed zip into Test or production
with a federated credential given on the command line (no profile, no prompt, no lock), optionally as stage and
upgrade; the release workflow of the template uses it. `push web` uploads and publishes only changed web resources; `push plugin` prints the registration plan and
executes it with `--apply`. `env diff` exits with 1 when the solution source, the registration or the web resources
differ from Dev. Root npm scripts: `push:web`, `push:plugin`, `env:diff` (they need a `dev` profile).

The `data` commands (ADR 0026 and 0050, library `D365Tools.ConfigData`) move configuration and reference data in the
format of the Configuration Migration tool: `--data` is a folder with `data_schema.xml`, `data.xml` and optionally
`deletions.json`, or a CMT zip. `data export` writes the records the schema selects into a deterministic `data.xml`.
`data import` matches records by id, then by their `updateCompare` fields, plans creates, updates, associations and
the deactivations and deletions of the deletion list, and runs them with `--apply` in `ExecuteMultiple` batches;
records only in the environment are reported and kept. With a profile, `data import` only runs against Dev and holds
the deployment lock while writing; Test and production are reached in pipeline mode with the same options as
`solution deploy`, where profile and lock options are refused. `data diff` exits with 1 when an import would change
anything or the environment has extra records. `data convert` rewrites a folder or zip into another folder or zip
without a connection.

`plugin manifest` reads the registration attributes (`[PluginStep]`, `[PluginImage]`, `[CustomApi]` and its
parameters) of a compiled plug-in assembly through a metadata-only load context, so no plug-in code runs, and
writes the registration manifest (`schemas/plugin-registration.schema.json`, ADR 0041). Without `--out` the
manifest goes to standard output. With `--check` the `--out` file is compared instead of written: exit code 0 when
it is up to date, 1 when it differs or is missing. `dvt push plugin` registers the manifest in Dev.

Global options: `--json`, `--verbose`, `--no-color` (also `NO_COLOR`). Profiles never contain secrets; a secret
is only given as a reference.

## Output

Successful state-changing commands print nothing. With `--json` every command writes one JSON line to standard
output (camelCase, no null properties); errors go to standard error as `{"error":{"key","message","exitCode"}}`.
Diagnostics (`--verbose`, warnings, the device code prompt) always go to standard error.

## Exit codes

| Code | Meaning                                                                                                             |
| ---- | ------------------------------------------------------------------------------------------------------------------- |
| 0    | Success                                                                                                             |
| 1    | Operational error (missing profile, connection failure, generator findings, outdated manifest, env diff, data diff) |
| 2    | Usage error (invalid command line, plain secret instead of a reference)                                             |
| 3    | Authentication error (sign-in, secret, certificate, token file, token cache)                                        |
| 4    | Guard refused the operation (for example a write to a production environment)                                       |

Errors are printed as `error <key>: <English text>`; texts come from the embedded catalog and never contain
tokens or secrets.
