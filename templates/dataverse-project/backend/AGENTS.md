<!-- SPDX-License-Identifier: MIT -->

# Backend: plug-ins and custom APIs

Area rules for `backend/`. The project rules in `../AGENTS.md` apply first; `README.md` here explains the layout,
signing and the single-assembly build.

## Commands

```bash
npm run gen                                    # after any change to metadata/, d365tools.config.json or i18n/
dotnet build backend/Plugins -c Release -f net462 --nologo -v q
dotnet test backend/Plugins.Tests --settings backend/Plugins.Tests/coverage.runsettings --collect:"XPlat Code Coverage"
dotnet tool run dvt -- plugin manifest backend/Plugins/bin/Release/net462/Acme.Plugins.dll --out backend/Plugins/registration.json
dotnet tool run dvt -- new plugin <Name> --table <logical name> --message <Message> --dry-run
dotnet tool run dvt -- new custom-api <unique-name> --dry-run
```

`--check` on `dvt plugin manifest` compares instead of writing; the repository tests and `ci.yml` fail while
`registration.json` is out of date.

## Plug-in rules

- Derive from `ProjectPluginBase`, override `Execute(PluginExecution execution)` and make the class `sealed partial`.
- **Registration is code:** `[PluginStep]`, `[PluginImage]` (always with explicit columns), `[CustomApi]`,
  `[CustomApiRequestParameter]`, `[CustomApiResponseProperty]`, with generated constants
  (`Account.EntityLogicalName`, `Account.Fields.*`, `...Request.ParameterNames.*`). The generated registration check
  verifies message, table, stage, mode and images before `Execute` runs; do not repeat it in code and do not compare
  `context.MessageName` or `context.Stage` to strings.
- **Business conditions** only through `execution.Context.Expect()` (`ChangedAny`, `MaxDepth`, `NotReentrant`) and
  `ShouldRun()`. A business condition that is not met ends the plug-in silently; a wrong registration is an error.
- **Data access** only through `GetTarget<T>()`, `GetPreImage<T>()`, `GetPostImage<T>()`, `GetMerged<T>()`,
  `GetInput<T>()` and `SetOutput()`. Never `context.InputParameters[...]`, entity images by string or `ToEntity<T>()`.
- **Services** explicitly as user or system: `execution.AsUser()` / `execution.AsSystem()`. Retrieve only the
  columns you need, never all columns, and keep service calls out of loops (query once or batch).
- **Stateless:** dependencies are created per execution; no mutable static fields, no caches. Only immutable,
  thread-safe data (for example a parsed validation script) may live in a `static readonly` field.
- **Errors:** `throw new D365Exception(TextKeys..., new TranslationArgument("name", value))`. Never a free-text
  exception, never a text literal for users. Map foreign exceptions to your own key; technical details go to the
  trace log only, without personal data.
- **Business rules** live in plain static classes (see `ScoreRules.cs`) so they are testable without a context.
- **Validation** shared with the forms is written once in `frontend/validation/` and called from plug-ins through the
  validation runtime; never re-implement a rule in C#.
- `AssemblyVersion` stays fixed (only `FileVersion` changes), otherwise every registration breaks.
- No `Thread.Sleep`, `Task.Run`, `async void`, `new HttpClient()`, `ExecuteMultiple` or `ExecuteTransaction` in
  plug-ins; no ILMerge. Long or external work goes to a custom API, a service endpoint or an asynchronous step.
- Asynchronous steps run in `PostOperation` only; filtering attributes only on `Update`; no pre-image on `Create`,
  no post-image on `Delete`.

## Analyzers

The build treats these as errors (D365T004 is a warning that you still fix). The message names the fix.

| Id                    | Rule                                                                                 |
| --------------------- | ------------------------------------------------------------------------------------ |
| `D365T001`            | Late-bound access with a string literal (`entity["x"]`, `new Entity("x")`, ...)      |
| `D365T002`            | Literal access to input parameters or entity images                                  |
| `D365T003`            | All-columns requests                                                                 |
| `D365T004`            | Organization service call inside a loop                                              |
| `D365T005`            | Mutable static field in a plug-in                                                    |
| `D365T006`            | `Thread.Sleep`, `Task.Run`, `async void`, `new HttpClient()` in a plug-in            |
| `D365T007`-`D365T013` | Inconsistent registration attributes (stage, mode, filters, images, duplicate steps) |
| `D365T014`            | Registration attributes on a class that is not a plug-in                             |
| `D365T015`            | Plug-in with registration attributes that is not `partial`                           |

Never suppress them with `#pragma`, `NoWarn` or `.editorconfig`; change the code.

## Tests

- MSTest with the fakes of `D365Tools.Testing`: `PluginContextBuilder`, `PluginRunner.Execute<TPlugin>(context, service)`
  and `InMemoryOrganizationService`. NSubstitute only for your own interfaces. No other test or mocking frameworks.
- Seed `usersettings.uilanguageid` (1033, 1031) to test the translated errors in each language, as
  `AccountNumberPluginTests.cs` does. Assert error keys, not texts.
- Cover every branch, every error key and every registration of the class; at least 90 % line coverage.
- Unit tests never need a Dataverse environment.
