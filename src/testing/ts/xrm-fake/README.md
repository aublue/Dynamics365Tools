# @d365tools/xrm-fake

In-memory fake of the model-driven apps client API (`Xrm`) for unit tests with Vitest. It lets form
scripts run without a browser or a Dataverse environment.

- A form context built from a short declarative description, with columns, controls, tabs and
  sections.
- Test helpers to fire form events (OnLoad, OnSave, OnChange, PreSearch, TabStateChange, subgrid
  OnLoad, ...) and to inspect what the script did (notifications, filters, visibility, ...).
- An in-memory `Xrm.WebApi` with call counting and failure injection.
- Recording stubs for `Xrm.Navigation` and `Xrm.Utility`.

The fakes implement the types from `@types/xrm` (version 9.0.97), so they can be passed wherever
code expects `Xrm.FormContext`, `Xrm.Events.EventContext`, `Xrm.WebApi` and so on. Tests need
`"types": ["xrm"]` (or an equivalent reference) in their `tsconfig.json`.

License: MIT.

## Building a form

```ts
import { createFormContext } from "@d365tools/xrm-fake";

const form = createFormContext({
  entityName: "account",
  id: "11111111-1111-1111-1111-111111111111", // omit for a create form
  primaryAttribute: "name",
  attributes: {
    name: { type: "string", value: "Contoso", requiredLevel: "required" },
    creditlimit: { type: "money", value: 0 },
    industrycode: {
      type: "optionset",
      value: 1,
      options: [
        { value: 1, text: "Accounting" },
        { value: 2, text: "Consulting" },
      ],
    },
    parentaccountid: { type: "lookup", value: null, targets: ["account"] },
  },
  controls: {
    header_name: { attribute: "name" }, // extra control bound to a column
    contacts: { type: "subgrid", entityName: "contact" },
  },
  tabs: {
    general: {
      sections: { main: { controls: ["name", "creditlimit", "parentaccountid", "contacts"] } },
    },
  },
  userSettings: { languageId: 1031 },
});
```

| Option                                                                                | Meaning                                                                                                                                                                                                                                                                                                       |
| ------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `entityName`                                                                          | Logical name of the table.                                                                                                                                                                                                                                                                                    |
| `id`                                                                                  | Record id. Without it the form is a create form.                                                                                                                                                                                                                                                              |
| `primaryAttribute`                                                                    | Column returned by `getPrimaryAttributeValue()`.                                                                                                                                                                                                                                                              |
| `attributes`                                                                          | Columns: `type` (`string`, `memo`, `integer`, `decimal`, `double`, `money`, `boolean`, `optionset`, `multiselectoptionset`, `datetime`, `lookup`), `value`, `requiredLevel`, `submitMode` and type-specific settings (`options`, `targets`, `isPartyList`, `min`, `max`, `precision`, `maxLength`, `format`). |
| `controls`                                                                            | Extra controls. Every column without a control of the same name gets one automatically.                                                                                                                                                                                                                       |
| `tabs`                                                                                | Tabs with `label`, `visible`, `displayState` and `sections` listing control names.                                                                                                                                                                                                                            |
| `formType`                                                                            | Defaults to Update (2) with an id, otherwise Create (1).                                                                                                                                                                                                                                                      |
| `forms`                                                                               | Entries of the form selector.                                                                                                                                                                                                                                                                                 |
| `asyncTimeoutMs`                                                                      | Limit for promises returned by OnLoad and OnSave handlers. Default 10 000 (the documented platform limit).                                                                                                                                                                                                    |
| `userSettings`, `organizationLanguageId`, `clientUrl`, `appName`, `isAutoSaveEnabled` | Values of the global context.                                                                                                                                                                                                                                                                                 |

`form` is a `FakeFormContext`, which implements `Xrm.FormContext`. To reach the fake parts with
their full types, use `form.attribute(name)`, `form.control(name)`, `form.gridControl(name)`,
`form.tab(name)` and `form.section(tab, section)`. They throw a clear error when the part does not
exist.

## Testing an OnChange handler

```ts
function onCreditLimitChange(context: Xrm.Events.EventContext): void {
  const formContext = context.getFormContext();
  const limit = formContext.getAttribute<Xrm.Attributes.NumberAttribute>("creditlimit");
  const control = formContext.getControl<Xrm.Controls.StandardControl>("creditlimit");
  if ((limit?.getValue() ?? 0) > 1_000_000) {
    control?.setNotification("Credit limit too high.", "creditlimit.max");
  } else {
    control?.clearNotification("creditlimit.max");
  }
}

it("warns about a high credit limit", () => {
  form.attribute("creditlimit").addOnChange(onCreditLimitChange);

  form.attribute("creditlimit").simulateUserInput(2_000_000);

  expect(form.control("creditlimit").getNotifications()).toEqual([
    { uniqueId: "creditlimit.max", messages: ["Credit limit too high."], level: "ERROR" },
  ]);
});
```

Like the real API, `setValue()` does not fire OnChange. Use `fireOnChange()` or
`simulateUserInput(value)` (set value, then fire OnChange).

## Testing OnLoad and OnSave

```ts
const result = await form.triggerLoad({ handlers: [MyForm.onLoad] });
expect(result.timedOutHandlers).toEqual([]);

form.data.entity.addOnSave(onSave);
const save = await form.triggerSave({ saveMode: SaveMode.SaveAndClose });
expect(save.defaultPrevented).toBe(true);
```

- `triggerLoad({ handlers, dataLoadState })` runs `handlers` (the form editor registrations), then
  handlers added with `ui.addOnLoad`, then `data.addOnLoad`, then `ui.addLoaded`.
- `triggerSave({ saveMode })` runs the OnSave handlers and returns `{ defaultPrevented, saved,
timedOutHandlers, handlerError? }`. Unless the save is canceled it marks all columns as not dirty,
  gives a new record an id, switches the form type to Update, then runs OnPostSave and data OnLoad
  (state Save).
- Handlers may return promises. They run one after another; each promise is awaited up to
  `asyncTimeoutMs` unless the handler called `getEventArgs().disableAsyncTimeout()`. Handlers that
  exceed the limit are listed in `timedOutHandlers`; for OnSave this cancels the save.
- Errors and rejections of handlers propagate to the test, except after `preventDefaultOnError()`,
  where they cancel the save and are returned as `handlerError`.
- `form.data.save()`, `form.data.entity.save()` and `form.data.refresh(save)` use the same
  pipeline; `save()` rejects when the save is canceled. `form.failNextSave(errorInfo)` makes the next
  save fail (OnPostSave reports `getIsSaveSuccess() === false`).
- `SaveMode`, `FormType` and `FormDataLoadState` contain the numeric values of the client API enums,
  which cannot be referenced directly when `isolatedModules` is on.

## Business process flow

Give the form spec a `process` (`id`, `name`, `stages`, optional `activeStage` and `status`) to
get `formContext.data.process` with `getActiveProcess()`, `getActiveStage()`, `getSelectedStage()`
and the registration of the five events (`addOnPreStageChange`, `addOnStageChange`,
`addOnStageSelected`, `addOnPreProcessStatusChange`, `addOnProcessStatusChange` and their
`remove*` counterparts). Trigger them with `triggerPreStageChange`, `triggerStageChange`,
`triggerStageSelected`, `triggerPreProcessStatusChange` and `triggerProcessStatusChange`. The two
pre triggers return `{ defaultPrevented }`; the others move the active or selected stage or set
the process status.

## Controls, tabs and the form UI

| Fake                       | Test helpers                                                                                                                                  |
| -------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------- |
| `FakeControl` (field)      | `getNotifications()`, `hasFocus()`, `triggerOutputChange()`                                                                                   |
| `FakeControl` (lookup)     | `triggerPreSearch()` returns the filters the PreSearch handlers added, `getCustomFilters()`, `getCustomViews()`, `triggerLookupTagClick(tag)` |
| `FakeControl` (option set) | `getOptions()`, `addOption()`, `removeOption()`, `clearOptions()` keep a per-control option list                                              |
| `FakeGridControl`          | `triggerLoad()`, `refreshCount`, `ribbonRefreshCount`                                                                                         |
| `FakeTab`                  | `triggerTabStateChange()`, `hasFocus()`; `setDisplayState()` fires TabStateChange when the state changes                                      |
| `FakeUi`                   | `getFormNotifications()`, `isClosed()`, `ribbonRefreshCount`, `getFormEntityName()`, `formSelector.getNavigations()`                          |
| `FakeAttribute`            | `simulateUserInput(value)`, `getValidity()`, `getTargets()`                                                                                   |

```ts
const lookup = form.control("parentaccountid");
lookup.addPreSearch(addActiveFilter);

expect(lookup.triggerPreSearch()).toEqual([{ filter: "<filter>...</filter>" }]);
```

## Web API

```ts
const xrm = createXrm();
xrm.WebApi.addRecord("account", { accountid: PARENT_ID, name: "Parent Ltd." });

expect(await loadParentName(form, xrm.WebApi)).toBe("Parent Ltd.");
expect(xrm.WebApi.callCount("retrieveRecord")).toBe(1);

xrm.WebApi.failNext("createRecord"); // the next createRecord rejects
```

- Records are plain objects stored per table under the key `<table>id` (lower-case GUID without
  braces). `addRecord`, `getRecord` and `getRecords` seed and inspect the store without counting
  calls.
- `createRecord`, `retrieveRecord`, `retrieveMultipleRecords`, `updateRecord` and `deleteRecord`
  work on the store and return copies. Missing records reject with an `XrmWebApiError` carrying
  `errorCode` `RECORD_NOT_FOUND`; duplicate ids with `DUPLICATE_RECORD`.
- `calls` lists every call; `callCount(operation)` counts them. `failNext(operation, error?)` queues
  a failure for the next call of an operation.

**Supported query subset.** Options may start with `?` and must be URL-encoded where needed.

| Option        | Support                                                                                                                                                                 |
| ------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `$select=a,b` | Returns the listed columns plus the primary key.                                                                                                                        |
| `$filter`     | Only `field eq literal`, optionally joined with `and`. Literals: `'text'` (`''` escapes a quote; compared case-insensitively), numbers, `true`, `false`, `null`, GUIDs. |
| `$top=n`      | Limits the result.                                                                                                                                                      |

Anything else (`$expand`, `$orderby`, `ne`/`gt`/`or`, functions, `fetchXml`, paging beyond
`maxPageSize`) throws an `XrmFakeError` explaining what is supported. `execute` and
`executeMultiple` reject as unsupported.

## Navigation and Utility

```ts
const { xrm, uninstall } = installXrm(globalThis); // for code that reads the global Xrm
xrm.Navigation.answerConfirmDialogs(true);

expect(await confirmDelete()).toBe(true);
expect(xrm.Navigation.callsOf("openConfirmDialog")).toEqual([[{ text: "Delete?" }]]);
uninstall();
```

- `FakeNavigation` records every call (`calls`, `callsOf(method)`). Alert, error dialogs, `openForm`
  and `navigateTo` resolve immediately. Confirm dialogs use the answers queued with
  `answerConfirmDialogs`; without an answer they reject, so a test never passes on an unplanned
  dialog.
- `Xrm.Utility` supports `showProgressIndicator`/`closeProgressIndicator` (`progressIndicator`
  holds the current message, `calls` the history) and `getGlobalContext()`.
- `createXrm({ formContext })` shares the form's global context; otherwise pass the global context
  options (`userSettings`, ...) directly.
- `installXrm(target = globalThis, xrm = createXrm())` publishes the fake as `Xrm`; `uninstall()`
  restores the previous value.

## Limits

- Members without a sensible offline behaviour throw an `XrmFakeError` naming the member, for
  example the business process API beyond what is listed above (`setActiveProcess`, `moveNext`, ...), `getDataXml`, quick view controls, subgrid
  relationship/view selector/URL, most of `Xrm.Utility`, `Xrm.Device`, `Xrm.Encoding`,
  `Xrm.Panel`, `Xrm.App` and the deprecated `Xrm.Page` and `Xrm.Mobile`. Deprecated global context
  members (for example `getUserId()`, `userSettings.securityRoles`) throw as well; use their
  replacements.
- Values are checked against the column type and option set; invalid values throw instead of being
  ignored. Dirty tracking compares the current value with the last loaded or saved value.
- Saving does not check required columns or control notifications.
- Load order of the different OnLoad registrations and the sequential execution of async handlers
  are fixed choices of the fake, documented above.
- Event sources: form, tab and save events report `formContext.data.entity`.
