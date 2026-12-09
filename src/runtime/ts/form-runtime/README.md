# @d365tools/form-runtime

Runtime for form scripts of model-driven apps: one OnLoad entry per form, dependency injection
without decorators, and handlers that are registered, ordered and isolated by the loader.

License: MIT.

## Entry point

Each form has exactly one entry file. Its `onLoad` export is the only handler registered in the
form editor (event OnLoad, with "pass execution context as first parameter" enabled). The entry
contains no logic, only the list of scripts and services.

```ts
// AccountMainForm.entry.ts
export const onLoad = createFormEntry<AccountMainFormContext>({
  scripts: [AddressScript, CreditCheckScript, OwnerScript],
  services: [bindClass(AccountServiceToken, AccountService)],
  translations: [account_creditLimitTooHigh],
});
```

On the first OnLoad of a form instance the loader creates the scripts, registers their handlers and
runs `onLoad`, then `onDataLoad`. Further OnLoad events of the same form instance (the platform
raises OnLoad again after a save or refresh) are ignored, so nothing is registered twice. Later data
loads reach `onDataLoad` through the data OnLoad event with the state 2 (save) or 3 (refresh).
`onDataLoad` runs at most once per data load: when the first OnLoad itself has the state 2 or 3,
the entry runs `onDataLoad` for it, and the first data OnLoad event with that same state (the
event of that load) is consumed instead of running it again; every later event runs it.

A failure while starting (dependency cycle, missing registration, failing constructor) is logged and
shown as a form notification; the form stays usable. Reporting never throws: if the translator
fails, the notification shows the plain message key, and a failing notification is only logged. `verifyFormEntry(config)` checks a
configuration for cycles and missing registrations without a form; call it in a unit test per entry.

## Form scripts

A script is a small class with one task. It implements only the handlers it needs (`IOnLoad`,
`IOnSave`, `IOnChange`, ...; `IFormScript<TForm>` combines them) and provides a `logger`. Scripts
never call `addOnChange`, `addOnSave` and so on themselves, and never touch the global `Xrm`.

```ts
export class AddressScript implements IOnLoad<Form>, IOnSave<Form>, IOnChange<Form> {
  static readonly scriptName = "AddressScript";
  static readonly inject = [Tokens.Logger, AccountServiceToken] as const;
  constructor(
    readonly logger: ILogger,
    private readonly accounts: IAccountService,
  ) {}

  readonly onChange: FieldHandlers<Form> = [
    on([Account.Fields.Name, Account.Fields.Address1_Line1], this.updateDescription),
    on([Account.Fields.ParentAccountId], this.loadParentData, true),
    runOnLoad(on([Account.Fields.CreditLimit], this.updateLimitVisibility)),
  ];

  onLoad(context: LoadEventContext<Form>): Promise<void> { ... }
  onSave(context: SaveEventContext<Form>): void {
    if (tooHigh) context.preventDefault(new D365Error(account_creditLimitTooHigh.key, { max }));
  }

  updateDescription(context: FieldEventContext<Form>): void { ... }
  loadParentData(context: FieldEventContext<Form>, force: boolean): Promise<void> { ... }
}
```

| Area             | Handlers                                                                                                    |
| ---------------- | ----------------------------------------------------------------------------------------------------------- |
| Form             | `onLoad` (once per form instance), `onDataLoad` (every data load), `onSave` (before saving), `onPostSave`   |
| Columns          | `onChange` (list)                                                                                           |
| Lookups          | `onPreSearch`, `onLookupTagClick` (lists)                                                                   |
| Controls         | `onOutputChange` (list)                                                                                     |
| Tabs             | `onTabStateChange` (list)                                                                                   |
| Subgrids         | `onSubgridLoad` (list)                                                                                      |
| Business process | `onPreStageChange`, `onStageChange`, `onStageSelected`, `onPreProcessStatusChange`, `onProcessStatusChange` |

Every script declares `static scriptName`. The name appears in all log entries of the script, and
bundlers minify class names; the entry types therefore require it (`FormScriptClass`). Without one
the runtime falls back to the class name. A subclass declares its own.

List handlers are entries `{ fields, handler, params }` created with `on(fields, handler, ...params)`.
`fields` accepts only names of the form type, `params` is checked against the handler signature, and
the loader binds the handler to its script before calling it, so `this` is the script. A part that is missing on the form is logged
as a warning and skipped.

`runOnLoad(on(...))` additionally runs an `onChange` entry once per column while the form loads,
right after the `onLoad` of its script (skipped when that `onLoad` failed), for example to show or
hide fields depending on the current value.

Handler lists name methods without calling them (`this.updateDescription`). That is the project
style, and the loader binds every handler to its script, so the TypeScript ESLint rule
`@typescript-eslint/unbound-method` is a false positive there. The shareable config turns it off
only for form-script files and keeps it on elsewhere:

```ts
// eslint.config.ts
import { formScriptLintConfig } from "@d365tools/form-runtime/eslint";
export default [...other, formScriptLintConfig()]; // **/*.script.ts and **/form-scripts/**
```

`setValue` does not raise OnChange on the platform, and the loader does not change that. Inject
`Tokens.FieldWriter` (`IFieldWriter<Form>`) and call `setAndNotify(name, value)` to set a value and
raise OnChange, so dependent handlers run without ordering tricks.

## Order and errors

- Scripts run after the scripts they inject and after the ones in `static runsAfter`; otherwise in
  the order of the `scripts` list. This order applies to every event.
- Handlers of one event run one after another. A returned promise is awaited before the next
  handler starts. Without asynchronous handlers everything runs synchronously, as PreSearch needs.
- A failing handler is logged through the logger of its script, with the script name, and does not
  stop other scripts. For `onLoad`, scripts that depend on the failed script are skipped.
- `onSave`: `context.preventDefault(error?)` cancels the save and the remaining `onSave` handlers do
  not run; with a `D365Error` its translated text is shown as a form notification. A failing handler
  cancels the save as well (a thrown `D365Exception` shows its own error, anything else a generic
  text). The notification is removed on the next save attempt.

### Asynchronous OnLoad and OnSave

The platform awaits the promise of an OnLoad or OnSave handler only when the app settings **Async
onload handler** and **Async save handler** are enabled for the app. Without the save setting an
asynchronous `onSave` neither delays the save nor can it cancel it after its first `await`. The
platform waits at most 10 seconds for an awaited handler. The loader registers a single handler per
event, so this limit covers all scripts of the form together.

## Dependency injection

Every form instance and every command call gets its own container. Built-in tokens:

| Token                                           | Value                                                      |
| ----------------------------------------------- | ---------------------------------------------------------- |
| `Tokens.Logger`                                 | `ILogger` (console logger unless `logger` is configured)   |
| `Tokens.FormContext`, `Tokens.ExecutionContext` | form context and the execution context of the first OnLoad |
| `Tokens.Translator`                             | `ITranslator` in the language of the user                  |
| `Tokens.WebApi`                                 | the platform `Xrm.WebApi`                                  |
| `Tokens.UserSettings`                           | `Xrm.UserSettings`                                         |
| `Tokens.FieldWriter`                            | `IFieldWriter`: `setAndNotify` (form scripts only)         |
| `Tokens.PrimaryControl`                         | primary control of a command (commands only)               |

`services` lists classes (registered as their own key) and bindings created with `bindClass`,
`bindValue` or `bindFactory`. Services may replace built-in tokens.

## Logging

Scripts log through the injected `ILogger`. `ConsoleLogger` is the only code that writes to the
console. Its level defaults to `warn` and is raised with the query string parameter
`d365tools.log=debug` or the local storage item `d365tools.log`. At `debug` the loader logs the run
order of the scripts. Log messages are keys (`LogKeys`); details are in the context object.

Every form load gets a correlation id (a random UUID, or `createCorrelationId` of the entry
configuration). It is added as `correlationId` to the context of every log entry that goes through
the injected logger, so the entries of one load can be followed in the console and in telemetry.

The time of every `onSave` handler is measured. When all handlers together take longer than
`saveWarningMs` of the entry configuration (default 2000 ms), a warning `formRuntime.saveSlow` with
the total and the time per script is logged, because the platform limits asynchronous save handlers
to 10 seconds. The `clock` option replaces `performance.now()` in tests.

## Commands

Command bar actions need a named function and cannot be registered in code. They use
`createCommand`, with `PrimaryControl` passed as the first parameter of the action:

```ts
export const approve = createCommand<Xrm.FormContext>({ command: ApproveCommand });
```

`ApproveCommand` implements `ICommand` (`execute(context, ...args)`), is created through the same
dependency injection and may also serve as an enable rule, because the result of `execute` is
returned.
