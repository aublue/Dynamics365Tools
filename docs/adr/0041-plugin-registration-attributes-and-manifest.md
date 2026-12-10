# 41. Plug-in registration attributes and registration manifest

- Status: Accepted
- Date: 2026-12-10

## Context

ADR 0017 makes an attribute on the plug-in class the only source of a step registration and lets the CLI turn the
compiled assembly into a registration file. This ADR fixes the attribute model, the file format, how ids stay stable
so that registering again is idempotent, how the user a step runs as is named without user ids in code, and what is
left for later.

## Decision

- **Attributes in the runtime shared items** (MIT, `D365Tools.Runtime.Plugins`), compiled into every plug-in. They
  are declarations only; the runtime never reads them and uses no reflection.
  - `[PluginStep(message, table, stage, mode = Synchronous)]`, or `[PluginStep(message, stage, mode)]` for
    message-only steps (custom API messages, `Associate`). Named: `ExecutionOrder` (default 1),
    `FilteringAttributes` (generated `Fields` constants), `Name`, `Description`, `AsyncAutoDelete`, `RunAs`
    (`CallingUser`, `System`, `User`), `RunAsUserKey`, `ConfigurationKey`. Repeatable per class.
  - `[PluginImage(name, PluginImageType.Pre|Post|Both, columns...)]`; the name is also the alias. Without `Step` the
    image belongs to every step of the class, with `Step = "<step name>"` only to that step. Repeatable.
  - `[CustomApi(uniqueName)]` with `DisplayName`, `Description`, `BindingType`, `BoundTable`, `IsFunction`,
    `IsPrivate`, `AllowedStepType`, `ExecutePrivilegeName`, plus repeatable
    `[CustomApiRequestParameter(name, type)]` (`IsOptional`, `Table`, `DisplayName`, `Description`) and
    `[CustomApiResponseProperty(name, type)]`. The class is the API's main-operation plug-in.
  - Enum values are the platform numbers. `PluginImageType` (not `ImageType`) follows the existing `PluginStage` and
    `PluginMode` names and avoids a clash with generated option sets.
- **Analyzer rules D365T007 to D365T014** check the declarations at build time: asynchronous only in PostOperation;
  filtering attributes only for Update; no pre-image on Create, no post-image on Delete or before PostOperation; a
  table for table-bound messages; no duplicate message/table/stage on one class; consistent options
  (`AsyncAutoDelete` needs asynchronous mode, `RunAs = User` needs a key and vice versa, no step in MainOperation);
  images name a declared step and list columns; registration attributes only on `IPlugin` classes. Attributes are
  matched by full name, because each plug-in compiles its own copy.
- **`dvt plugin manifest <assembly> [--out file] [--check]`** (AGPL, `D365Tools.Registration`) loads the assembly into
  a `MetadataLoadContext` whose resolver knows only the .NET runtime directory, which forwards the .NET Framework
  names. No plug-in code runs. Attributes from other assemblies (for example the SDK) are skipped; the registration
  attributes always resolve because they live in the plug-in assembly.
- **Manifest format** (`schemas/plugin-registration.schema.json`, format version 1): assembly (name, fixed assembly
  version, culture, public key token), plug-in types with steps and images, custom APIs with parameters. Enum values
  are camelCase names; absent values are left out. Every list is sorted (types by name; steps by message, table and
  stage; images, columns and parameters by name), the JSON is indented with two spaces, LF and a final line end, so
  equal declarations give byte-equal files. `--check` compares with the committed file (line ends ignored) and exits
  with 1 on a difference.
- **Deterministic ids**: version 5 UUIDs (SHA-1, RFC 9562) in one project namespace, from
  `assembly:<name>`, `type:<assembly>/<type>`, `step:<assembly>/<type>/<message>/<table>/<stage number>`,
  `image:<step id>/<name>`, `customapi:<unique name>`, `customapi-request:<api>/<name>`,
  `customapi-response:<api>/<name>`. Mode, rank, filters and names are not part of a step id, so changing them updates
  the step; moving a step to another type, message, table or stage replaces it. The tool rejects two steps with the
  same id and images that name an unknown step.
- **Run-as and configuration by key**: code names a user (`RunAsUserKey`) or an unsecure configuration
  (`ConfigurationKey`) by a key. A later per-environment mapping resolves the key to a user or value at registration
  time, so no user id or environment value is compiled into a plug-in. Secure configuration is not declared in code.

## Consequences

- The registration is reviewed in code and in the committed manifest; CI can run `--check` to catch a manifest that
  was not regenerated.
- A test project builds a net462 sample plug-in and compares its manifest with a golden file.
- Test projects are recognized by the `.Tests.csproj` suffix, so fixture projects such as the sample plug-in below
  `tests/` are not run as tests or used as mutation test projects.

## Deferred

- Registering a manifest in Dataverse (create or update by id, delete what is no longer declared, Dev only and behind
  a dry run), and writing the registration into the solution source. Test and production still receive steps only
  through the managed solution.
- The per-environment mapping of run-as user keys and configuration keys.
- The source generator that derives the execution-context check from the step attributes (ADR 0017); since
  delivered by ADR 0052.
- Secure configuration, plug-in packages (dependent assemblies) and workflow activities.

## Revisit when

- The platform supports more filtered messages or images for further messages.
- Plug-in packages make a manifest per package instead of per assembly necessary.
