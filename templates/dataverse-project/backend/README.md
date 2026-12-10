<!-- SPDX-License-Identifier: MIT -->

# Backend: plug-ins and custom APIs

```text
backend/
  Plugins/            net462 plug-in assembly (Acme.Plugins), signed; also builds for net11.0 for the tests
    registration.json   registration manifest, written by `dvt plugin manifest`
    Generated/i18n/     C# keys and catalog, generated from ../../i18n/*.json
    template.snk        PUBLIC template key (see "Signing")
  Plugins.Tests/      MSTest project (D365Tools.Testing + D365Tools.Testing.Data), no Dataverse needed
  EarlyBound/         generated early-bound model (shared project, imported by Plugins)
```

`AccountNumberPlugin` (steps on `account` create and update) and `CalculateScorePlugin` (custom API
`acme_CalculateScore`) are the reference implementations. Copy them; do not start from a blank file.

## Add a plug-in

Shortcut: `dvt new plugin <Name> --table <logical> --message <Message>` (or `dvt new custom-api <unique_name>`) writes the class, the
attribute, the expectation and a test from the reference implementations; the steps below explain what to add by hand.

1. **Model.** Add the table or custom API to `metadata/` (snapshot) and to `d365tools.config.json`
   (`earlyBound.tables`, `earlyBound.customApis`). Run `npm run gen`. Never type a schema name as a string.
2. **Texts.** Add every message the plug-in can show to `i18n/en.json` and `i18n/de.json` (a placeholder is written
   `{name}`), then run `npm run gen`. The keys appear as `TextKeys.<Path>`. An unused key is a generator error.
3. **Class.** Derive from `ProjectPluginBase` (not `PluginBase`: it adds the project texts) and override
   `Execute(PluginExecution execution)`. The class holds no state between calls.
   - Make the class `partial`: the registration check is generated into it from the attributes (step 4) and runs
     before `Execute` (message, table, stage, mode, images). Analyzer D365T015 reports a class that is not partial.
   - Check business conditions with `execution.Context.Expect()...ShouldRun()` (`ChangedAny`, `MaxDepth`,
     `NotReentrant`) and end silently when they are not met.
   - Read data with `GetTarget<T>()`, `GetPreImage<T>()`, `GetMerged<T>()` (pre-image overlaid with the target) and
     `GetInput<T>()` / `SetOutput()` for custom APIs.
   - Report a problem with `throw new D365Exception(TextKeys..., new TranslationArgument("name", value))`. The user sees
     the text in their language; anything else becomes a generic error with the correlation id.
   - Use `execution.AsUser()` / `AsSystem()` for service calls; retrieve only the columns you need
     (`Account.Fields.*`), and keep service calls out of loops (the analyzers enforce both).
   - Keep business rules in plain static classes (see `ScoreRules`) so they test without a context.
4. **Registration.** Describe it with attributes on the class: `[PluginStep]` and `[PluginImage]` for steps,
   `[CustomApi]`, `[CustomApiRequestParameter]` and `[CustomApiResponseProperty]` for a custom API. Use early-bound
   constants (`Account.EntityLogicalName`, `Account.Fields.AccountNumber`, `...Request.ParameterNames.*`).
5. **Manifest.** Build `Plugins` for `net462`, then write the manifest and commit it:

   ```sh
   dotnet build backend/Plugins -f net462
   dvt plugin manifest backend/Plugins/bin/Debug/net462/Acme.Plugins.dll --out backend/Plugins/registration.json
   ```

   The repository tests fail while `registration.json` is out of date (`--check` does the same on the command line).

6. **Tests.** Add a test class to `Plugins.Tests`: build the context with `PluginContextBuilder`, run it with
   `PluginRunner.Execute<TPlugin>(context, service)` and use `InMemoryOrganizationService` as the service. Seed
   `usersettings.uilanguageid` (1033 English, 1031 German) to test the translated errors, as in
   `AccountNumberPluginTests`. Cover every branch and every error key in each language.

## Signing

Dataverse accepts only strong-name signed plug-in assemblies. `Plugins/template.snk` is a **public template key** that
everyone who uses this template shares; it only makes the template build. Create your own key before you register an
assembly anywhere, keep it out of public repositories and point the project at it:

```sh
dotnet build backend/Plugins -p:PluginKeyFile=/path/to/your.snk
```

(or set `PluginKeyFile` in `Plugins.csproj`). Changing the key changes the `publicKeyToken` in `registration.json`.
The compiler signs with RSA-SHA1. On Linux distributions that forbid it (Fedora: error `invalid digest`), the project
sets `OPENSSL_CONF` to `Plugins/openssl-allow-sha1.cnf` for the compiler process when the variable is not set.

## Single assembly

The net462 assembly contains the runtime, the error and translation code and the early-bound model as source, so it
has no dependency besides the plug-in SDK and can be registered as one file. The net11.0 build references the same
code as projects; it exists for the tests and is never registered.
