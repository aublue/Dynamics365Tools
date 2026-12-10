# D365Tools.Scaffolding

Scaffolding for projects made from `templates/dataverse-project`. License: AGPL-3.0-only (the generated code is MIT). Target framework: `net11.0`. The commands are part of `dvt` (`dvt new ...`, see `D365Tools.Cli`). Design: `docs/adr/0045`.

```text
dvt new plugin <Name> --table <logical> --message Create|Update|Upsert|Assign|Delete|SetState [--stage PreValidation|PreOperation|PostOperation] [--mode Synchronous|Asynchronous]
dvt new custom-api <unique_name> [--display-name <text>] [--description <text>]
dvt new form-script <table> <Form> <Name>
dvt new i18n-key <key> --en <text> --de <text>
dvt new pcf <Namespace> <Name>
```

Every command takes `--dry-run` (print the file operations, write nothing) and `--root <dir>` (otherwise `d365tools.config.json` is searched upwards). Existing files are never overwritten. With `--json` the operations are written as one JSON line.

## Templates

`Templates/*.tpl` are embedded resources with `%%Token%%` placeholders. They follow the reference plug-in, custom API, form scripts and PCF control of the template; the tests render them into a copy of the template project and compile or type-check the result. Do not name a template `*.cs.tpl`: MSBuild reads `cs` as a culture.

## Form entry markers

`dvt new form-script` edits `<Form>.entry.ts` at the comments `// dvt:imports` (above it the import is added) and `// dvt:scripts` (above it the script is added to the `scripts` list). Keep both comments when you edit an entry.
