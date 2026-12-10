# 37. Plug-in runtime and test library target frameworks

- Status: Accepted
- Date: 2026-12-10

## Context

Plug-ins run on .NET Framework 4.6.2 in the Dataverse sandbox, but are developed and tested on Linux with .NET 11.
The plug-in runtime (base class, context checks, typed accessors) and the testing library must work on both sides,
the sandbox cannot load arbitrary dependent assemblies, and errors must reach the user translated and keyed.

## Decision

- **Runtime via shared items:** `D365Tools.Runtime.Plugins.projitems` is imported by each plug-in project, so the
  runtime is compiled into the plug-in assembly (no ILMerge). A thin `net462;net11.0` project compiles the same
  items for CI, tests and packaging. The items use no reflection and no packages beyond the Xrm SDK; types are
  public. The plug-in project still references `D365Tools.Runtime.Errors` and `.I18n` (plug-in package) and needs
  the nullable attribute polyfills on net462.
- **Testing library multi-targets `net462;net11.0`:** net462 against `Microsoft.CrmSdk.CoreAssemblies`, net11.0
  against `Microsoft.PowerPlatform.Dataverse.Client`; never both in one target framework. Tests run on net11.0.
- **Two kinds of context rule:** requirements (message, stage, mode, table, target, images) describe the
  registration and always throw. Conditions (`MaxDepth`, `NotReentrant`, `ChangedAny`, `ChangedAll`) throw from
  `Validate()` but make `ShouldRun()` return false, so a plug-in can end silently. Requirements are checked first;
  the first failure is reported with a `plugin.expect.*` key. `NotReentrant` sets a shared-variable marker per step
  (or explicit scope) and looks for it in the parent context chain.
- **Error mapping:** `PluginBase` maps a `D365Exception` to `InvalidPluginExecutionException` with the text
  `text (code)` in the user's language; every other exception becomes `plugin.unexpected` with the correlation id.
  Original details (type, message, stack) go to the trace log and telemetry only, with the code and arguments as
  structured values. No inner exception is attached to the platform exception.
- **Language resolution:** pluggable `ILanguageProvider`; the default reads `uilanguageid` of the initiating
  user's `usersettings` with the system service, lazily (only when an error is formatted) and once per execution,
  mapped with the same LCID table as the TypeScript runtime. If the lookup fails the fallback language applies.
  The initiating user is used rather than `UserId`, because a step may run as a service user while the message is
  shown to the person who started the operation.
- **Composition root per execution:** `ConfigureServices` registers factories in a small per-execution registry;
  services, organization services and the language are cached only for that execution.
- **Runtime texts:** a hand-written key and catalog class in the generated shape, until runtime texts move to i18n
  resource files.

## Consequences

- One source for both frameworks; net462-only API gaps surface in the CI build of the thin project.
- A test project that references two plug-in projects sees the runtime types twice (use one plug-in project per
  test project or an extern alias).
- The default language lookup costs one retrieve, only on the error path.

## Revisit when

- Errors and I18n are offered as shared items too, so single-assembly plug-ins need no plug-in package. (Done: the
  `D365Tools.Runtime.Plugins` source package compiles them into net462 plug-ins, see [ADR 0051](0051-packaging-nuget-npm-and-dotnet-new-template.md).)
- Runtime texts get resource files and a generated catalog.
- The platform exposes the user language in the execution context.
