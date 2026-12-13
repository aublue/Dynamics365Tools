# Client API coverage

<!-- Generated from docs/client-api-coverage.json by `npm run docs:client-api`. Do not edit. -->

Inventory of the [model-driven apps Client API](https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference) (reviewed 2026-12-13; on-premises: [9.1 reference](https://learn.microsoft.com/dynamics365/customerengagement/on-premises/developer/clientapi/reference?view=op-9-1)) and what the toolkit implements and tests for each member. Live-verified members: none.

## Legend

- **9.1 on-prem**: documented for Dynamics 365 Customer Engagement (on-premises) 9.1, the lab version (`unknown`: not verifiable from the on-premises reference).
- **Typed runtime**: `yes` = the form runtime or a `@d365tools` package calls or wraps the member (handler lists, `IFieldWriter`, save cancellation, notifications, Web API client); `partial` = reachable with checked names and `@types/xrm` types through the generated form context, without a wrapper; `no` = only through the raw platform object.
- **xrm-fake**: `yes` = implemented with platform behaviour; `partial` = present but simplified (fixed values, recorded only); `no` = missing or throws `XrmFakeError`.
- **Tests**: test files (package/file) that use the member; for members the fake does not support, tests that assert the clear error.
- **Live**: no client-side member has been verified against a real Dataverse or CRM environment yet.

## Summary

Counts per namespace. `a / b (p%)`: `a` members at `yes`, `b` at `yes` or `partial`, `p` = `b` in percent of all members.

| Namespace | Members | 9.1 on-prem | Typed runtime | xrm-fake | Tested |
| --- | --: | --: | --: | --: | --: |
| Execution context | 6 | 6 (100%) | 2 / 2 (33%) | 5 / 6 (100%) | 6 (100%) |
| Save event arguments | 8 | 3 (38%) | 2 / 2 (25%) | 8 / 8 (100%) | 8 (100%) |
| Other event arguments | 6 | 4 (67%) | 1 / 1 (17%) | 6 / 6 (100%) | 6 (100%) |
| Collections | 3 | 3 (100%) | 0 / 0 (0%) | 3 / 3 (100%) | 3 (100%) |
| formContext | 4 | 4 (100%) | 2 / 2 (50%) | 4 / 4 (100%) | 4 (100%) |
| formContext.data | 9 | 9 (100%) | 1 / 1 (11%) | 8 / 9 (100%) | 9 (100%) |
| formContext.data.entity | 13 | 11 (85%) | 2 / 2 (15%) | 12 / 12 (92%) | 13 (100%) |
| formContext.data.process (business process flow) | 25 | 21 (84%) | 5 / 5 (20%) | 13 / 13 (52%) | 14 (56%) |
| Process, stage and step objects | 16 | 16 (100%) | 0 / 0 (0%) | 8 / 10 (63%) | 10 (63%) |
| formContext.ui | 20 | 16 (80%) | 2 / 2 (10%) | 15 / 20 (100%) | 20 (100%) |
| formContext.ui.formSelector | 7 | 5 (71%) | 0 / 0 (0%) | 6 / 7 (100%) | 7 (100%) |
| formContext.ui.headerSection | 6 | 0 (0%) | 0 / 0 (0%) | 6 / 6 (100%) | 6 (100%) |
| formContext.ui.navigation (navigation items) | 6 | 6 (100%) | 0 / 0 (0%) | 0 / 0 (0%) | 0 (0%) |
| formContext.ui.process (process control) | 5 | 5 (100%) | 0 / 0 (0%) | 4 / 4 (80%) | 5 (100%) |
| formContext.ui.quickForms (quick view controls) | 13 | 13 (100%) | 0 / 13 (100%) | 0 / 0 (0%) | 0 (0%) |
| formContext.ui.tabs | 14 | 12 (86%) | 1 / 1 (7%) | 12 / 12 (86%) | 12 (86%) |
| Tab sections | 7 | 7 (100%) | 0 / 0 (0%) | 7 / 7 (100%) | 7 (100%) |
| Columns (attributes) | 29 | 28 (97%) | 4 / 29 (100%) | 24 / 28 (97%) | 28 (97%) |
| Controls: standard (all field controls) | 19 | 15 (79%) | 3 / 16 (84%) | 16 / 17 (89%) | 17 (89%) |
| Controls: lookup | 10 | 8 (80%) | 2 / 8 (80%) | 8 / 10 (100%) | 10 (100%) |
| Controls: choice / choices (option set) | 4 | 3 (75%) | 0 / 4 (100%) | 3 / 4 (100%) | 4 (100%) |
| Controls: date | 2 | 2 (100%) | 0 / 2 (100%) | 2 / 2 (100%) | 2 (100%) |
| Controls: IFRAME and web resource | 7 | 6 (86%) | 0 / 5 (71%) | 0 / 0 (0%) | 0 (0%) |
| Controls: knowledge base search | 11 | 11 (100%) | 0 / 0 (0%) | 0 / 0 (0%) | 0 (0%) |
| Controls: timeline and timer | 2 | 2 (100%) | 0 / 0 (0%) | 0 / 0 (0%) | 0 (0%) |
| Subgrid: GridControl | 12 | 12 (100%) | 1 / 12 (100%) | 3 / 7 (58%) | 11 (92%) |
| Subgrid: Grid, rows and view selector | 17 | 17 (100%) | 0 / 15 (88%) | 0 / 3 (18%) | 3 (18%) |
| Events | 23 | 17 (74%) | 15 / 15 (65%) | 16 / 16 (70%) | 16 (70%) |
| Xrm.App | 7 | 0 (0%) | 0 / 0 (0%) | 0 / 0 (0%) | 1 (14%) |
| Xrm.Copilot | 11 | 0 (0%) | 0 / 0 (0%) | 0 / 0 (0%) | 0 (0%) |
| Xrm.Device | 6 | 6 (100%) | 0 / 0 (0%) | 0 / 0 (0%) | 1 (17%) |
| Xrm.Encoding | 5 | 5 (100%) | 0 / 0 (0%) | 0 / 0 (0%) | 1 (20%) |
| Xrm.Navigation | 8 | 7 (88%) | 0 / 0 (0%) | 6 / 8 (100%) | 8 (100%) |
| Xrm.Panel | 1 | 1 (100%) | 0 / 0 (0%) | 0 / 0 (0%) | 1 (100%) |
| Xrm.Utility | 12 | 10 (83%) | 1 / 1 (8%) | 3 / 3 (25%) | 4 (33%) |
| Global context (Xrm.Utility.getGlobalContext()) | 13 | 12 (92%) | 1 / 1 (8%) | 2 / 9 (69%) | 9 (69%) |
| Global context: client | 5 | 5 (100%) | 0 / 0 (0%) | 4 / 4 (80%) | 5 (100%) |
| Global context: organizationSettings | 12 | 10 (83%) | 0 / 0 (0%) | 3 / 3 (25%) | 3 (25%) |
| Global context: userSettings | 15 | 14 (93%) | 1 / 1 (7%) | 10 / 11 (73%) | 11 (73%) |
| Xrm.WebApi | 10 | 10 (100%) | 5 / 5 (50%) | 5 / 8 (80%) | 10 (100%) |
| Deprecated members (no longer in the reference) | 13 | 13 (100%) | 0 / 0 (0%) | 1 / 1 (8%) | 1 (8%) |
| **Total** | 422 | 355 (84%) | 51 / 145 (34%) | 223 / 261 (62%) | 276 (65%) |

## Top 20 gaps

1. **Option set filtering per control** (`controls-optionset/getOptions`): Dependent choices are among the most common form scripts. The fake filters faithfully but omits the platform's blank option, and the toolkit offers no typed helper or generated option values for filtering.
2. **Lookup custom filters applied to a search** (`controls-lookup/addCustomFilter`): Filters are only recorded; the fake cannot show which records a filtered lookup offers, so wrong FetchXML filter fragments pass the tests. No typed builder for filter XML.
3. **Lookup custom views and default view** (`controls-lookup/addCustomView`): Views are only recorded; the FetchXML and layout XML are not validated.
4. **Subgrid view switching (view selector)** (`grid/ViewSelector.setCurrentView`): `getViewSelector()` throws in the fake and the runtime has no helper, so subgrid view switching cannot be unit tested.
5. **Subgrid rows and selection** (`grid/Grid.getRows`): The fake grid is always empty; scripts that count or read rows (`getRows`, `getSelectedRows`, `getTotalRecordCount`) cannot be tested.
6. **Subgrid refresh raising OnLoad** (`grid-control/refresh`): `refresh()` is only counted; it does not raise the subgrid OnLoad as the platform does.
7. **Quick view controls** (`quick-forms/getControl`): Quick view controls cannot be declared in the fake (`ui.quickForms` is empty); `isLoaded`/`refresh`/`getControl` cannot be tested.
8. **Required level enforced on save** (`attributes/setRequiredLevel`): The fake save ignores required columns, `setIsValid(false)` and control notifications, so a test cannot show that the platform would block a save.
9. **Business process flow navigation** (`form-context-data-process/moveNext`): `moveNext`, `movePrevious`, `setActiveStage`, `setActiveProcess`, `getActivePath` and steps throw; only the events and active/selected stage are faked.
10. **BPF process instances and status** (`form-context-data-process/setStatus`): `getProcessInstances`, `setActiveProcessInstance`, `getStatus`/`setStatus` on the process manager are missing.
11. **Tab content type and navigation items** (`tabs/setContentType`): `getContentType`/`setContentType` and the form navigation items (`ui.navigation.items`) are not supported.
12. **Global notifications** (`xrm-app/addGlobalNotification`): `Xrm.App.addGlobalNotification` is the supported app-level banner; it throws in the fake and has no runtime wrapper (online only, not on 9.1).
13. **Custom API / action calls** (`xrm-webapi/online.execute`): `Xrm.WebApi.online.execute`/`executeMultiple` reject in the fake and the typed Web API client has no execute; custom actions are common in real projects.
14. **Web API query subset** (`xrm-webapi/retrieveMultipleRecords`): The typed client emits `ne`, `gt`, `contains`, `$orderby`, `$expand` and paging, but the fake answers only `eq`/`and`, `$select` and `$top`, so client queries cannot be exercised end to end against the fake.
15. **Lookup dialog** (`xrm-utility/lookupObjects`): `Xrm.Utility.lookupObjects` throws; selection results cannot be scripted.
16. **Entity metadata** (`xrm-utility/getEntityMetadata`): `getEntityMetadata` throws; scripts that read option labels or attribute metadata at runtime cannot be tested.
17. **navigateTo / openForm results** (`xrm-navigation/navigateTo`): Calls are recorded but dialog and form results (`savedEntityReference`, dialog return values) cannot be scripted.
18. **Documented isOnPremises** (`global-context/isOnPremises`): The fake follows the `@types/xrm` name `isOnPremise`; code using the documented `isOnPremises` fails in tests although it works on the platform.
19. **IFRAME and web resource controls** (`controls-iframe/getContentWindow`): IFRAME/web resource controls cannot be declared; `getContentWindow`, `setSrc` and `getObject` cannot be tested.
20. **Editable grid events** (`events/Grid OnChange`): OnRecordSelect, grid OnChange and grid OnSave have neither runtime handler lists nor fake triggers.

## Members

### Execution context

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/execution-context>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `getDepth` | method | yes | no | partial | xrm-fake/attribute | Always returns 1. |
| `getEventArgs` | method | yes | yes | yes | xrm-fake/events, xrm-fake/usage, xrm-fake/control, xrm-fake/process, form-runtime/form-entry, form-runtime/ordering, form-runtime/wiring | The runtime reads the load and save arguments. |
| `getEventSource` | method | yes | no | yes | xrm-fake/events, xrm-fake/attribute, xrm-fake/control, form-runtime/wiring | Column, control or `data.entity` depending on the event. |
| `getFormContext` | method | yes | yes | yes | xrm-fake/events, xrm-fake/usage, xrm-fake/attribute, xrm-fake/process, form-runtime/form-entry, form-runtime/ordering, form-runtime/wiring | The runtime passes the form context to every handler (`context.formContext`). |
| `getSharedVariable` | method | yes | no | yes | xrm-fake/events | Shared variables live for one trigger, as on the platform. |
| `setSharedVariable` | method | yes | no | yes | xrm-fake/events |  |

### Save event arguments

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/save-event-arguments>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `disableAsyncTimeout` | method | no | no | yes | xrm-fake/events | Lifts the 10 s limit of the fake's async handler pipeline. |
| `getEntityReference` | method | no | no | yes | xrm-fake/events | PostSave arguments. |
| `getIsSaveSuccess` | method | no | no | yes | xrm-fake/events, form-runtime/ordering | PostSave arguments; false after `failNextSave()`. |
| `getSaveErrorInfo` | method | no | no | yes | xrm-fake/events | PostSave arguments; null after a successful save. |
| `getSaveMode` | method | yes | yes | yes | xrm-fake/events | Exposed as `SaveEventContext.saveMode`. |
| `isDefaultPrevented` | method | yes | no | yes | xrm-fake/events |  |
| `preventDefault` | method | yes | yes | yes | xrm-fake/events, xrm-fake/usage, form-runtime/features, form-runtime/ordering, form-runtime/wiring | `SaveEventContext.preventDefault(error?)` cancels the save and shows the translated error. |
| `preventDefaultOnError` | method | no | no | yes | xrm-fake/events | A failing handler then cancels the save and is returned as `handlerError`. |

### Other event arguments

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/events>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `getDataLoadState` | method | yes | yes | yes | xrm-fake/events, form-runtime/form-entry | Load and data OnLoad arguments; `DataLoadEventContext.dataLoadState`. |
| `disableAsyncTimeout (OnLoad)` | method | no | no | yes | xrm-fake/events | Load arguments. |
| `getTagValue` | method | no | no | yes | xrm-fake/control, form-runtime/wiring | OnLookupTagClick arguments (`triggerLookupTagClick`). |
| `getDirection` | method | yes | no | yes | xrm-fake/process | Stage change arguments. |
| `getStage` | method | yes | no | yes | xrm-fake/process | Stage change, stage selected and process status arguments. |
| `getStatus (process status)` | method | yes | no | yes | xrm-fake/process | Process status change arguments. |

### Collections

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/collections>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `forEach` | method | yes | no | yes | xrm-fake/building-blocks |  |
| `get` | method | yes | no | yes | xrm-fake/building-blocks, xrm-fake/control, xrm-fake/ui, xrm-fake/xrm | By name, index, predicate or without argument, like the platform. |
| `getLength` | method | yes | no | yes | xrm-fake/building-blocks, xrm-fake/control, xrm-fake/xrm |  |

### formContext

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/clientapi-form-context>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `data` | property | yes | no | yes | xrm-fake/attribute, xrm-fake/usage, xrm-fake/building-blocks, form-runtime/features, form-runtime/form-entry, form-runtime/verify, form-runtime/wiring, frontend/account-form |  |
| `ui` | property | yes | no | yes | xrm-fake/ui, form-runtime/features, form-runtime/form-entry, form-runtime/ordering, frontend/account-form |  |
| `getAttribute` | method | yes | yes | yes | xrm-fake/control, xrm-fake/attribute, xrm-fake/usage | Generated form types restrict the name and return the column type. |
| `getControl` | method | yes | yes | yes | xrm-fake/control, xrm-fake/usage, frontend/account-form | Generated form types restrict the name and return the control type. |

### formContext.data

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/formcontext-data>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `attributes` | property | yes | no | yes | xrm-fake/events, xrm-fake/usage, xrm-fake/defaults, xrm-fake/attribute, form-runtime/features, form-runtime/verify, form-runtime/wiring, frontend/account-form | Same collection as `data.entity.attributes`. |
| `entity` | property | yes | no | yes | xrm-fake/events, xrm-fake/usage, xrm-fake/attribute, form-runtime/form-entry, form-runtime/verify, frontend/account-form |  |
| `process` | property | yes | no | partial | xrm-fake/events, xrm-fake/defaults, form-runtime/wiring | See formContext.data.process. |
| `addOnLoad` | method | yes | yes | yes | xrm-fake/events, form-runtime/form-entry, form-runtime/ordering | The runtime registers it for `onDataLoad`. |
| `getIsDirty` | method | yes | no | yes | xrm-fake/events, xrm-fake/attribute | Compares with the last loaded or saved value. |
| `isValid` | method | yes | no | yes | xrm-fake/attribute | False when a column was marked invalid with `setIsValid(false)`. |
| `refresh` | method | yes | no | yes | xrm-fake/events, form-runtime/features, form-runtime/form-entry | Optional save, then data OnLoad with state Refresh. |
| `removeOnLoad` | method | yes | no | yes | xrm-fake/events |  |
| `save` | method | yes | no | yes | xrm-fake/events | Runs the fake save pipeline; rejects when the save is canceled. |

### formContext.data.entity

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/formcontext-data-entity>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `attributes` | property | yes | no | yes | xrm-fake/events, xrm-fake/usage, xrm-fake/defaults, xrm-fake/attribute, form-runtime/features, form-runtime/verify, form-runtime/wiring, frontend/account-form |  |
| `addOnPostSave` | method | no | yes | yes | xrm-fake/events | Runtime handler `onPostSave`. |
| `addOnSave` | method | yes | yes | yes | xrm-fake/events, xrm-fake/usage | Runtime handler `onSave` (one registration for all scripts). |
| `getDataXml` | method | yes | no | no | xrm-fake/events | Throws `XrmFakeError`. |
| `getEntityName` | method | yes | no | yes | xrm-fake/events, form-runtime/verify, form-runtime/wiring |  |
| `getEntityReference` | method | yes | no | yes | xrm-fake/events |  |
| `getId` | method | yes | no | yes | xrm-fake/events | `{GUID}` in upper case; empty on a create form until saved. |
| `getIsDirty` | method | yes | no | yes | xrm-fake/events, xrm-fake/attribute |  |
| `getPrimaryAttributeValue` | method | yes | no | yes | xrm-fake/events |  |
| `isValid` | method | yes | no | yes | xrm-fake/attribute |  |
| `removeOnPostSave` | method | no | no | yes | xrm-fake/events |  |
| `removeOnSave` | method | yes | no | yes | xrm-fake/events |  |
| `save` (deprecated) | method | yes | no | yes | xrm-fake/events | Deprecated: use `formContext.data.save`. |

### formContext.data.process (business process flow)

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/formcontext-data-process>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `addOnPreProcessStatusChange` | method | no | yes | yes | xrm-fake/process | Runtime handler `onPreProcessStatusChange`; trigger `triggerPreProcessStatusChange`. |
| `addOnPreStageChange` | method | no | yes | yes | xrm-fake/process | Runtime handler `onPreStageChange`. |
| `addOnProcessStatusChange` | method | yes | yes | yes | xrm-fake/process | Runtime handler `onProcessStatusChange`. |
| `addOnStageChange` | method | yes | yes | yes | xrm-fake/process | Runtime handler `onStageChange`. |
| `addOnStageSelected` | method | yes | yes | yes | xrm-fake/process | Runtime handler `onStageSelected`. |
| `removeOnPreProcessStatusChange` | method | no | no | yes | xrm-fake/process |  |
| `removeOnPreStageChange` | method | no | no | yes | xrm-fake/process |  |
| `removeOnProcessStatusChange` | method | yes | no | yes | xrm-fake/process |  |
| `removeOnStageChange` | method | yes | no | yes | xrm-fake/process |  |
| `removeOnStageSelected` | method | yes | no | yes | xrm-fake/process |  |
| `getActiveProcess` | method | yes | no | yes | xrm-fake/process | Throws when the form spec has no `process`. |
| `setActiveProcess` | method | yes | no | no |  | Throws `XrmFakeError`. |
| `getEnabledProcesses` | method | yes | no | no |  |  |
| `getProcessInstances` | method | yes | no | no |  |  |
| `setActiveProcessInstance` | method | yes | no | no |  |  |
| `getInstanceId` | method | yes | no | no |  |  |
| `getInstanceName` | method | yes | no | no |  |  |
| `getStatus` | method | yes | no | no |  | Only the process object (`getActiveProcess().getStatus()`) has a status in the fake. |
| `setStatus` | method | yes | no | no |  | Use `triggerProcessStatusChange` in tests. |
| `getActiveStage` | method | yes | no | yes | xrm-fake/process |  |
| `setActiveStage` | method | yes | no | no | xrm-fake/process | Use `triggerStageChange({ stage })` in tests. |
| `getActivePath` | method | yes | no | no |  |  |
| `getSelectedStage` | method | yes | no | yes | xrm-fake/process |  |
| `moveNext` | method | yes | no | no |  |  |
| `movePrevious` | method | yes | no | no |  |  |

### Process, stage and step objects

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/formcontext-data-process>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `Process.getId` | method | yes | no | yes | xrm-fake/process |  |
| `Process.getName` | method | yes | no | yes | xrm-fake/process |  |
| `Process.getStages` | method | yes | no | yes | xrm-fake/process |  |
| `Process.isRendered` | method | yes | no | partial | xrm-fake/process | Always true. |
| `Stage.getCategory` | method | yes | no | yes | xrm-fake/process |  |
| `Stage.getEntityName` | method | yes | no | yes | xrm-fake/process |  |
| `Stage.getId` | method | yes | no | yes | xrm-fake/process |  |
| `Stage.getName` | method | yes | no | yes | xrm-fake/process |  |
| `Stage.getNavigationBehavior` | method | yes | no | no |  |  |
| `Stage.getStatus` | method | yes | no | yes | xrm-fake/process | Active or inactive, from the active stage. |
| `Stage.getSteps` | method | yes | no | partial | xrm-fake/process | Always an empty collection; steps cannot be declared. |
| `Step.getAttribute` | method | yes | no | no |  | No step objects. |
| `Step.getName` | method | yes | no | no |  |  |
| `Step.getProgress` | method | yes | no | no |  |  |
| `Step.isRequired` | method | yes | no | no |  |  |
| `Step.setProgress` | method | yes | no | no |  |  |

### formContext.ui

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/formcontext-ui>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `controls` | property | yes | no | yes | xrm-fake/ui, xrm-fake/usage, xrm-fake/control, form-runtime/features, form-runtime/verify, form-runtime/wiring |  |
| `tabs` | property | yes | no | yes | xrm-fake/ui, xrm-fake/usage, xrm-fake/control, form-runtime/features, form-runtime/verify, form-runtime/wiring | Generated forms export the tab names as constants. |
| `quickForms` | property | yes | no | partial | xrm-fake/ui | Always an empty collection. |
| `navigation` | property | yes | no | partial | xrm-fake/ui | `items` is always empty. |
| `formSelector` | property | yes | no | yes | xrm-fake/ui |  |
| `headerSection` | property | no | no | yes | xrm-fake/ui |  |
| `footerSection` | property | no | no | yes | xrm-fake/ui |  |
| `process` | property | yes | no | partial | xrm-fake/ui, form-runtime/wiring | See formContext.ui.process. |
| `addOnLoad` | method | yes | no | yes | xrm-fake/ui, xrm-fake/control, form-runtime/form-entry, form-runtime/ordering | The runtime uses the OnLoad handler registered in the form editor instead. |
| `addLoaded` | method | no | no | yes | xrm-fake/ui | Runs after all OnLoad handlers in `triggerLoad`. |
| `clearFormNotification` | method | yes | yes | yes | xrm-fake/ui | The runtime clears its save error notification. |
| `close` | method | yes | no | yes | xrm-fake/ui | Recorded (`isClosed()`). |
| `getFormType` | method | yes | no | yes | xrm-fake/ui | Create without id, Update with id or as configured; Update after the first save. |
| `getViewPortHeight` | method | yes | no | partial | xrm-fake/ui | Fixed 1080. |
| `getViewPortWidth` | method | yes | no | partial | xrm-fake/ui | Fixed 1920. |
| `refreshRibbon` | method | yes | no | yes | xrm-fake/ui, xrm-fake/control | Counted (`ribbonRefreshCount`). |
| `removeOnLoad` | method | yes | no | yes | xrm-fake/ui, xrm-fake/control |  |
| `removeLoaded` | method | no | no | yes | xrm-fake/ui |  |
| `setFormEntityName` | method | yes | no | yes | xrm-fake/ui | Recorded (`getFormEntityName()`). |
| `setFormNotification` | method | yes | yes | yes | xrm-fake/ui | The runtime shows load and save errors as form notifications. |

### formContext.ui.formSelector

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/formcontext-ui-formselector>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `getCurrentItem` | method | yes | no | yes | xrm-fake/ui | Returns the first form of the spec. |
| `items` | property | yes | no | yes | xrm-fake/ui | From the `forms` option of the spec. |
| `getId` | method | yes | no | yes | xrm-fake/ui |  |
| `getLabel` | method | yes | no | yes | xrm-fake/ui |  |
| `getVisible` | method | no | no | yes | xrm-fake/ui |  |
| `navigate` | method | yes | no | partial | xrm-fake/ui | Recorded (`formSelector.getNavigations()`); no form switch. |
| `setVisible` | method | no | no | yes | xrm-fake/ui |  |

### formContext.ui.headerSection

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/formcontext-ui-headersection>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `getBodyVisible` | method | no | no | yes | xrm-fake/ui |  |
| `getCommandBarVisible` | method | no | no | yes | xrm-fake/ui |  |
| `getTabNavigatorVisible` | method | no | no | yes | xrm-fake/ui |  |
| `setBodyVisible` | method | no | no | yes | xrm-fake/ui |  |
| `setCommandBarVisible` | method | no | no | yes | xrm-fake/ui |  |
| `setTabNavigatorVisible` | method | no | no | yes | xrm-fake/ui |  |

### formContext.ui.navigation (navigation items)

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/formcontext-ui-navigation>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `getId` | method | yes | no | no |  | No navigation items can be declared; `navigation.items` is empty. |
| `getLabel` | method | yes | no | no |  |  |
| `getVisible` | method | yes | no | no |  |  |
| `setFocus` | method | yes | no | no |  |  |
| `setLabel` | method | yes | no | no |  |  |
| `setVisible` | method | yes | no | no |  |  |

### formContext.ui.process (process control)

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/formcontext-ui-process>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `getDisplayState` | method | yes | no | yes | xrm-fake/ui |  |
| `getVisible` | method | yes | no | yes | xrm-fake/ui |  |
| `reflow` | method | yes | no | no | xrm-fake/ui | Throws `XrmFakeError`. |
| `setDisplayState` | method | yes | no | yes | xrm-fake/ui |  |
| `setVisible` | method | yes | no | yes | xrm-fake/ui |  |

### formContext.ui.quickForms (quick view controls)

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/formcontext-ui-quickforms>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `getControl` | method | yes | partial | no |  | Quick view controls cannot be declared in the fake; the collection is empty. Generated forms type them as `QuickFormControl`. |
| `getControlType` | method | yes | partial | no |  |  |
| `getDisabled` | method | yes | partial | no |  |  |
| `getLabel` | method | yes | partial | no |  |  |
| `getName` | method | yes | partial | no |  |  |
| `getParent` | method | yes | partial | no |  |  |
| `getVisible` | method | yes | partial | no |  |  |
| `isLoaded` | method | yes | partial | no |  |  |
| `refresh` | method | yes | partial | no |  |  |
| `setDisabled` | method | yes | partial | no |  |  |
| `setFocus` | method | yes | partial | no |  |  |
| `setLabel` | method | yes | partial | no |  |  |
| `setVisible` | method | yes | partial | no |  |  |

### formContext.ui.tabs

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/formcontext-ui-tabs>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `sections` | property | yes | no | yes | xrm-fake/ui, xrm-fake/usage |  |
| `addTabStateChange` | method | yes | yes | yes | xrm-fake/ui | Runtime handler list `onTabStateChange`. |
| `getContentType` | method | no | no | no |  |  |
| `getDisplayState` | method | yes | no | yes | xrm-fake/ui, form-runtime/wiring |  |
| `getLabel` | method | yes | no | yes | xrm-fake/ui |  |
| `getName` | method | yes | no | yes | xrm-fake/ui, form-runtime/wiring |  |
| `getParent` | method | yes | no | yes | xrm-fake/ui |  |
| `getVisible` | method | yes | no | yes | xrm-fake/ui |  |
| `removeTabStateChange` | method | yes | no | yes | xrm-fake/ui |  |
| `setContentType` | method | no | no | no |  |  |
| `setDisplayState` (deprecated) | method | yes | no | yes | xrm-fake/ui | Fires TabStateChange when the state changes, like the platform. Deprecation announced (use `setFocus`). |
| `setFocus` | method | yes | no | yes | xrm-fake/ui | Recorded (`hasFocus()`). |
| `setLabel` | method | yes | no | yes | xrm-fake/ui |  |
| `setVisible` | method | yes | no | yes | xrm-fake/ui |  |

### Tab sections

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/formcontext-ui-tab-sections>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `controls` | property | yes | no | yes | xrm-fake/ui, xrm-fake/control |  |
| `getLabel` | method | yes | no | yes | xrm-fake/ui, xrm-fake/control |  |
| `getName` | method | yes | no | yes | xrm-fake/ui, xrm-fake/control |  |
| `getParent` | method | yes | no | yes | xrm-fake/ui, xrm-fake/control |  |
| `getVisible` | method | yes | no | yes | xrm-fake/ui, xrm-fake/control |  |
| `setLabel` | method | yes | no | yes | xrm-fake/ui, xrm-fake/control |  |
| `setVisible` | method | yes | no | yes | xrm-fake/ui, xrm-fake/control |  |

### Columns (attributes)

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/attributes>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `controls` | property | yes | partial | yes | xrm-fake/usage, xrm-fake/defaults, form-runtime/features, form-runtime/verify, form-runtime/wiring, validation/form | Controls bound to the column. |
| `addOnChange` | method | yes | yes | yes | xrm-fake/attribute, xrm-fake/usage | Runtime handler list `onChange` (`on([...], handler)`, `runOnLoad`). |
| `fireOnChange` | method | yes | yes | yes | xrm-fake/attribute, form-runtime/features, form-runtime/ordering, form-runtime/wiring | `IFieldWriter.setAndNotify` sets and fires. |
| `getAttributeType` | method | yes | partial | yes | xrm-fake/attribute, xrm-fake/events |  |
| `getFormat` | method | yes | partial | yes | xrm-fake/attribute | Null for columns without a format, as on the platform. |
| `getInitialValue` | method | yes | partial | yes | xrm-fake/attribute | Platform: boolean and option set columns only; the fake answers for every type. |
| `getIsDirty` | method | yes | partial | yes | xrm-fake/attribute, xrm-fake/events |  |
| `getIsPartyList` | method | yes | partial | yes | xrm-fake/attribute | Lookup columns. |
| `getMax` | method | yes | partial | yes | xrm-fake/attribute | Number columns. |
| `getMaxLength` | method | yes | partial | yes | xrm-fake/attribute | Text columns; default 100. |
| `getMin` | method | yes | partial | yes | xrm-fake/attribute | Number columns. |
| `getName` | method | yes | partial | yes | xrm-fake/attribute, xrm-fake/events, form-runtime/wiring |  |
| `getOption` | method | yes | partial | yes | xrm-fake/attribute | Option set columns, by value or label. |
| `getOptions` | method | yes | partial | yes | xrm-fake/attribute | Option set columns; all options of the column (control filtering does not change it, as on the platform). |
| `getParent` | method | yes | partial | yes | xrm-fake/attribute |  |
| `getPrecision` | method | yes | partial | yes | xrm-fake/attribute, xrm-fake/defaults | Number columns. |
| `getRequiredLevel` | method | yes | partial | yes | xrm-fake/attribute |  |
| `getSelectedOption` | method | yes | partial | yes | xrm-fake/attribute |  |
| `getSubmitMode` | method | yes | partial | yes | xrm-fake/attribute |  |
| `getText` | method | yes | partial | yes | xrm-fake/attribute |  |
| `getUserPrivilege` | method | yes | partial | partial | xrm-fake/attribute | Always full privileges (no field security). |
| `getValue` | method | yes | yes | yes | xrm-fake/attribute, xrm-fake/usage, form-runtime/features, form-runtime/wiring, frontend/account-form | Validation runtime reads values into its snapshot. |
| `isValid` | method | yes | partial | no |  | Not declared by `@types/xrm` 9.0.97 for columns; the fake has no column `isValid`. |
| `removeOnChange` | method | yes | partial | yes | xrm-fake/attribute |  |
| `setIsValid` | method | no | partial | partial | xrm-fake/attribute | Stored; `data.isValid()` reflects it, but the fake save is not blocked. |
| `setPrecision` | method | yes | partial | yes | xrm-fake/attribute |  |
| `setRequiredLevel` | method | yes | partial | partial | xrm-fake/attribute | Stored only: the fake save does not enforce required columns. |
| `setSubmitMode` | method | yes | partial | partial | xrm-fake/attribute | Stored only: the fake save does not use it. |
| `setValue` | method | yes | yes | yes | xrm-fake/attribute, xrm-fake/usage, xrm-fake/events, validation/form, frontend/account-form | Checked against column type and options; does not fire OnChange (platform behaviour). `setAndNotify` wraps it. |

### Controls: standard (all field controls)

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/controls>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `addNotification` | method | yes | partial | yes | xrm-fake/control | Level and actions are recorded (`getNotifications()`). |
| `clearNotification` | method | yes | yes | yes | xrm-fake/control, xrm-fake/usage | Validation runtime clears its messages. |
| `getAttribute` | method | yes | partial | yes | xrm-fake/control, xrm-fake/usage, xrm-fake/attribute |  |
| `getControlType` | method | yes | partial | yes | xrm-fake/control | standard, lookup, optionset or subgrid. |
| `getDisabled` | method | yes | partial | yes | xrm-fake/control |  |
| `getLabel` | method | yes | partial | yes | xrm-fake/control, xrm-fake/ui |  |
| `getName` | method | yes | partial | yes | xrm-fake/control, xrm-fake/ui, xrm-fake/attribute, form-runtime/wiring |  |
| `getOutputs` | method | no | partial | partial | xrm-fake/control | Always an empty dictionary. |
| `addOnOutputChange` | method | no | yes | yes | xrm-fake/control | Runtime handler list `onOutputChange`; trigger `triggerOutputChange`. |
| `removeOnOutputChange` | method | no | no | yes | xrm-fake/control |  |
| `getParent` | method | yes | partial | yes | xrm-fake/control, xrm-fake/ui, xrm-fake/attribute | Throws when the control is not placed in a section. |
| `getValue` | method | yes | no | no |  | Value as the user types; not in `@types/xrm` 9.0.97. |
| `getVisible` | method | yes | partial | yes | xrm-fake/control, xrm-fake/ui |  |
| `setDisabled` | method | yes | partial | yes | xrm-fake/control |  |
| `setFocus` | method | yes | partial | yes | xrm-fake/control, xrm-fake/ui | Recorded (`hasFocus()`). |
| `setLabel` | method | yes | partial | yes | xrm-fake/control, xrm-fake/ui |  |
| `setNotification` | method | yes | yes | yes | xrm-fake/control, xrm-fake/usage | Validation runtime shows its messages on the controls of a column. |
| `setVisible` | method | yes | partial | yes | xrm-fake/control, xrm-fake/ui |  |
| `addEventHandler` | method | no | no | no |  | Custom events of code components. |

### Controls: lookup

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/controls>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `addCustomFilter` | method | yes | partial | partial | xrm-fake/control, form-runtime/wiring | Recorded and returned by `triggerPreSearch()`; not applied to any search result (the fake has no lookup search). |
| `addCustomView` | method | yes | partial | partial | xrm-fake/control | Recorded (`getCustomViews()`); no view is applied. |
| `addOnLookupTagClick` | method | no | yes | yes | xrm-fake/control | Runtime handler list `onLookupTagClick`; trigger `triggerLookupTagClick`. |
| `addPreSearch` | method | yes | yes | yes | xrm-fake/control | Runtime handler list `onPreSearch`; `triggerPreSearch()` runs the handlers. |
| `getDefaultView` | method | yes | partial | yes | xrm-fake/control |  |
| `getEntityTypes` | method | yes | partial | yes | xrm-fake/control | Defaults to the column targets. |
| `removeOnLookupTagClick` | method | no | no | yes | xrm-fake/control |  |
| `removePreSearch` | method | yes | no | yes | xrm-fake/control |  |
| `setDefaultView` | method | yes | partial | yes | xrm-fake/control | Stored only. |
| `setEntityTypes` | method | yes | partial | yes | xrm-fake/control |  |

### Controls: choice / choices (option set)

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/controls>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `addOption` | method | yes | partial | yes | xrm-fake/control | Inserted at the index into the control's option list. |
| `clearOptions` | method | yes | partial | yes | xrm-fake/control |  |
| `getOptions` | method | no | partial | partial | xrm-fake/control, xrm-fake/attribute | Faithful filtering (removed options disappear), but the platform's blank option is not included. |
| `removeOption` | method | yes | partial | yes | xrm-fake/control | Removes the option from the control's `getOptions()`; the column keeps all options. |

### Controls: date

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/controls>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `getShowTime` | method | yes | partial | yes | xrm-fake/control | Date-time columns only. |
| `setShowTime` | method | yes | partial | yes | xrm-fake/control |  |

### Controls: IFRAME and web resource

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/controls>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `getContentWindow` | method | no | partial | no |  | IFRAME/web resource controls cannot be declared in the fake. |
| `getInitialUrl` | method | yes | partial | no |  |  |
| `getObject` | method | yes | partial | no |  |  |
| `getSrc` | method | yes | partial | no |  |  |
| `setSrc` | method | yes | partial | no |  |  |
| `getData` (deprecated) | method | yes | no | no |  | Silverlight web resources; deprecated. |
| `setData` (deprecated) | method | yes | no | no |  | Silverlight web resources; deprecated. |

### Controls: knowledge base search

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/controls>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `addOnPostSearch` | method | yes | no | no |  | Knowledge base search controls cannot be declared in the fake. |
| `addOnResultOpened` | method | yes | no | no |  |  |
| `addOnSelection` | method | yes | no | no |  |  |
| `getSearchQuery` | method | yes | no | no |  |  |
| `getSelectedResults` | method | yes | no | no |  |  |
| `getTotalResultCount` | method | yes | no | no |  |  |
| `openSearchResult` | method | yes | no | no |  |  |
| `removeOnPostSearch` | method | yes | no | no |  |  |
| `removeOnResultOpened` | method | yes | no | no |  |  |
| `removeOnSelection` | method | yes | no | no |  |  |
| `setSearchQuery` | method | yes | no | no |  |  |

### Controls: timeline and timer

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/controls>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `refresh` | method | yes | no | no |  | Timeline wall and timer controls cannot be declared in the fake. |
| `getState` | method | yes | no | no |  | Timer control. |

### Subgrid: GridControl

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/grids/gridcontrol>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `addOnLoad` | method | yes | yes | yes | xrm-fake/control, form-runtime/form-entry, form-runtime/ordering | Runtime handler list `onSubgridLoad`; trigger `triggerLoad()`. |
| `getEntityName` | method | yes | partial | yes | xrm-fake/control, form-runtime/verify, form-runtime/wiring |  |
| `getFetchXml` | method | yes | partial | partial | xrm-fake/control | Always an empty string. |
| `getGrid` | method | yes | partial | partial | xrm-fake/control | Always an empty grid; rows cannot be declared. |
| `getGridType` | method | yes | partial | no |  |  |
| `getRelationship` | method | yes | partial | no | xrm-fake/control | Throws `XrmFakeError`. |
| `getUrl` | method | yes | partial | no | xrm-fake/control | Throws `XrmFakeError`. |
| `getViewSelector` | method | yes | partial | no | xrm-fake/control | Throws `XrmFakeError`: view switching cannot be tested. |
| `openRelatedGrid` | method | yes | partial | no | xrm-fake/control | Throws `XrmFakeError`. |
| `refresh` | method | yes | partial | partial | xrm-fake/control, form-runtime/features, form-runtime/form-entry | Counted (`refreshCount`); does not raise subgrid OnLoad. |
| `refreshRibbon` | method | yes | partial | partial | xrm-fake/control | Counted (`ribbonRefreshCount`). |
| `removeOnLoad` | method | yes | partial | yes | xrm-fake/control |  |

### Subgrid: Grid, rows and view selector

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/grids>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `Grid.getRows` | method | yes | partial | partial | xrm-fake/control | Always empty. |
| `Grid.getSelectedRows` | method | yes | partial | partial | xrm-fake/control | Always empty. |
| `Grid.getTotalRecordCount` | method | yes | partial | partial | xrm-fake/control | Always 0. |
| `GridRow.data` | property | yes | partial | no |  | No rows. |
| `GridRow.getData` (deprecated) | method | yes | partial | no |  | Deprecated: use `GridRow.data`. |
| `GridRowData.entity` | property | yes | partial | no |  |  |
| `GridRowData.getEntity` (deprecated) | method | yes | partial | no |  | Deprecated: use `GridRowData.entity`. |
| `GridEntity.attributes` | property | yes | partial | no |  | Editable grids. |
| `GridEntity.getEntityName` | method | yes | partial | no |  |  |
| `GridEntity.getEntityReference` | method | yes | partial | no |  |  |
| `GridEntity.getId` | method | yes | partial | no |  |  |
| `GridEntity.getPrimaryAttributeValue` | method | yes | partial | no |  |  |
| `GridAttribute.getName / getValue / setValue / getRequiredLevel / setRequiredLevel` | method | yes | no | no |  | Editable grid cells. |
| `GridCell.getLabel / getDisabled / setDisabled / setNotification / clearNotification` | method | yes | no | no |  | Editable grid cells. |
| `ViewSelector.getCurrentView` | method | yes | partial | no |  | `getViewSelector()` throws in the fake. |
| `ViewSelector.isVisible` | method | yes | partial | no |  |  |
| `ViewSelector.setCurrentView` | method | yes | partial | no |  |  |

### Events

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/events>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `Column OnChange` | event | yes | yes | yes | xrm-fake/usage, xrm-fake/attribute | `fireOnChange()` / `simulateUserInput(value)`. |
| `Form OnLoad` | event | yes | yes | yes | form-runtime/form-entry | `triggerLoad({ handlers, dataLoadState })`; the runtime entry is the only editor-registered handler. |
| `Form Loaded` | event | no | no | yes | xrm-fake/events, xrm-fake/ui | `ui.addLoaded` handlers run at the end of `triggerLoad`. |
| `Form OnSave` | event | yes | yes | yes | xrm-fake/events, xrm-fake/usage | `triggerSave({ saveMode })`, async handlers with the 10 s limit, `preventDefaultOnError`. |
| `Form data OnLoad` | event | yes | yes | yes | xrm-fake/events, xrm-fake/control, xrm-fake/ui, form-runtime/form-entry, form-runtime/ordering | After save (state 2) and refresh (state 3). |
| `PostSave` | event | no | yes | yes | xrm-fake/events | Runs after every save attempt; `failNextSave()` simulates a server error. |
| `PreSearch` | event | yes | yes | yes | xrm-fake/control | `triggerPreSearch()` returns the filters the handlers added. |
| `PostSearch` | event | yes | no | no |  | Knowledge base search. |
| `OnLookupTagClick` | event | no | yes | yes | xrm-fake/control |  |
| `OnOutputChange` | event | no | yes | yes | xrm-fake/control |  |
| `TabStateChange` | event | yes | yes | yes | xrm-fake/ui |  |
| `Subgrid OnLoad` | event | yes | yes | yes | form-runtime/wiring | `refresh()` does not raise it; call `triggerLoad()`. |
| `OnPreStageChange` | event | no | yes | yes | xrm-fake/process |  |
| `OnStageChange` | event | yes | yes | yes | xrm-fake/process |  |
| `OnStageSelected` | event | yes | yes | yes | xrm-fake/process |  |
| `OnPreProcessStatusChange` | event | no | yes | yes | xrm-fake/process |  |
| `OnProcessStatusChange` | event | yes | yes | yes | xrm-fake/process |  |
| `Grid OnRecordSelect` | event | yes | no | no |  | Editable grids: no row model in the fake. |
| `Grid OnChange` | event | yes | no | no |  | Editable grids. |
| `Grid OnSave` | event | yes | no | no |  | Editable grids. |
| `OnReadyStateComplete` | event | yes | no | no |  | IFRAME controls. |
| `OnResultOpened` | event | yes | no | no |  | Knowledge base search. |
| `OnSelection` | event | yes | no | no |  | Knowledge base search. |

### Xrm.App

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/xrm-app>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `addGlobalNotification` | method | no | no | no |  | `Xrm.App` members throw `XrmFakeError`. |
| `clearGlobalNotification` | method | no | no | no | xrm-fake/xrm, xrm-fake/defaults |  |
| `sidePanes.createPane` | method | no | no | no |  |  |
| `sidePanes.getAllPanes` | method | no | no | no |  |  |
| `sidePanes.getPane` | method | no | no | no |  |  |
| `sidePanes.getSelectedPane` | method | no | no | no |  |  |
| `AppSidePane.close / select / navigate` | method | no | no | no |  | Pane objects. |

### Xrm.Copilot

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/xrm-copilot>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `addActionHandler` | method | no | no | no |  | Online only; not present on the fake `Xrm` (throws). |
| `addDefaultActionHandlers` | method | no | no | no |  |  |
| `executeEvent` | method | no | no | no |  |  |
| `executePrompt` | method | no | no | no |  |  |
| `getCurrentAgent` | method | no | no | no |  |  |
| `isM365CopilotEnabled` | method | no | no | no |  |  |
| `openM365CopilotPanel` | method | no | no | no |  |  |
| `removeActionHandler` | method | no | no | no |  |  |
| `removeDefaultActionHandlers` | method | no | no | no |  |  |
| `sendPromptToM365Copilot` | method | no | no | no |  |  |
| `updateContext` | method | no | no | no |  |  |

### Xrm.Device

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/xrm-device>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `captureAudio` | method | yes | no | no |  | Mobile capabilities; `Xrm.Device` members throw. |
| `captureImage` | method | yes | no | no |  |  |
| `captureVideo` | method | yes | no | no |  |  |
| `getBarcodeValue` | method | yes | no | no | xrm-fake/xrm |  |
| `getCurrentPosition` | method | yes | no | no |  |  |
| `pickFile` | method | yes | no | no |  |  |

### Xrm.Encoding

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/xrm-encoding>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `htmlAttributeEncode` | method | yes | no | no |  | `Xrm.Encoding` members throw; pure functions that a fake could implement cheaply. |
| `htmlDecode` | method | yes | no | no |  |  |
| `htmlEncode` | method | yes | no | no |  |  |
| `xmlAttributeEncode` | method | yes | no | no |  |  |
| `xmlEncode` | method | yes | no | no | xrm-fake/xrm, xrm-fake/defaults |  |

### Xrm.Navigation

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/xrm-navigation>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `navigateTo` | method | no | no | partial | xrm-fake/xrm | Recorded; resolves immediately without a result (dialog return values cannot be scripted). Not in the 9.1 on-premises reference: use `openForm`/`openWebResource` there. |
| `openAlertDialog` | method | yes | no | yes | xrm-fake/xrm | Recorded; resolves immediately. |
| `openConfirmDialog` | method | yes | no | yes | xrm-fake/xrm, xrm-fake/usage | Answers queued with `answerConfirmDialogs`; rejects without an answer. |
| `openErrorDialog` | method | yes | no | yes | xrm-fake/xrm | Recorded. |
| `openFile` | method | yes | no | yes | xrm-fake/xrm | Recorded. |
| `openForm` | method | yes | no | partial | xrm-fake/xrm | Recorded; always resolves with an empty `savedEntityReference`. |
| `openUrl` | method | yes | no | yes | xrm-fake/xrm | Recorded. |
| `openWebResource` | method | yes | no | yes | xrm-fake/xrm | Recorded. |

### Xrm.Panel

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/xrm-panel>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `loadPanel` | method | yes | no | no | xrm-fake/xrm, xrm-fake/defaults | Throws `XrmFakeError`. |

### Xrm.Utility

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/xrm-utility>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `closeProgressIndicator` | method | yes | no | yes | xrm-fake/xrm | State in `progressIndicator`, history in `calls`. |
| `getAllowedStatusTransitions` | method | yes | no | no |  | Throws `XrmFakeError`. |
| `getEntityMetadata` | method | yes | no | no |  | Throws `XrmFakeError`; no metadata store. |
| `getEntityMainFormDescriptor` | method | no | no | no |  |  |
| `getGlobalContext` | method | yes | yes | yes | xrm-fake/xrm | Runtime reads it for the global context services. |
| `getLearningPathAttributeName` | method | yes | no | no |  |  |
| `getPageContext` | method | no | no | no |  |  |
| `getResourceString` | method | yes | no | no | xrm-fake/xrm | The toolkit's i18n catalog replaces RESX web resources. |
| `invokeProcessAction` | method | yes | no | no |  |  |
| `lookupObjects` | method | yes | no | no |  | Lookup dialog results cannot be scripted. |
| `refreshParentGrid` | method | yes | no | no |  |  |
| `showProgressIndicator` | method | yes | no | yes | xrm-fake/xrm |  |

### Global context (Xrm.Utility.getGlobalContext())

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/xrm-utility/getglobalcontext>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `client` | property | yes | no | partial | xrm-fake/xrm, xrm-fake/defaults | See below. |
| `organizationSettings` | property | yes | no | partial | xrm-fake/xrm, xrm-fake/defaults |  |
| `userSettings` | property | yes | yes | partial | xrm-fake/xrm, xrm-fake/defaults, form-runtime/command, form-runtime/form-entry, form-runtime/ordering, i18n/units | `Tokens.UserSettings`; the translator reads `languageId`. |
| `getAdvancedConfigSetting` | method | yes | no | no |  |  |
| `getClientUrl` | method | yes | no | yes | xrm-fake/xrm | Configurable (`clientUrl`). |
| `getCurrentAppName` | method | yes | no | yes | xrm-fake/xrm | Configurable (`appName`). |
| `getCurrentAppProperties` | method | yes | no | no |  |  |
| `getCurrentAppUrl` | method | yes | no | partial | xrm-fake/xrm | Returns the client URL. |
| `getVersion` | method | yes | no | partial | xrm-fake/xrm, xrm-fake/defaults | Fixed `9.2.0.0` (the lab runs 9.1). |
| `getWebResourceUrl` | method | no | no | partial | xrm-fake/xrm | No cache token. |
| `isOnPremises` | method | yes | no | no |  | `@types/xrm` 9.0.97 declares `isOnPremise` (no trailing s); the fake implements that name (always false), so the documented `isOnPremises` throws. |
| `prependOrgName` | method | yes | no | partial | xrm-fake/xrm, xrm-fake/defaults | Returns the path unchanged. |
| `GetGlobalContext (ClientGlobalContext.js.aspx)` | function | yes | no | no |  | HTML web resources; `Xrm.Utility.getGlobalContext` is preferred. |

### Global context: client

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/xrm-utility/getglobalcontext/client>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `getClient` | method | yes | no | yes | xrm-fake/xrm, xrm-fake/defaults | Always `Web`. |
| `getClientState` | method | yes | no | yes | xrm-fake/xrm, xrm-fake/defaults | Always `Online`. |
| `getFormFactor` | method | yes | no | no | xrm-fake/xrm, xrm-fake/defaults |  |
| `isNetworkAvailable` | method | yes | no | yes | xrm-fake/xrm, xrm-fake/defaults | Always true. |
| `isOffline` | method | yes | no | yes | xrm-fake/xrm, xrm-fake/defaults | Always false. |

### Global context: organizationSettings

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/xrm-utility/getglobalcontext/organizationsettings>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `attributes` | property | yes | no | no |  |  |
| `baseCurrency` | property | yes | no | no |  |  |
| `baseCurrencyId` (deprecated) | property | yes | no | no |  | Deprecated: use `baseCurrency`. |
| `defaultCountryCode` | property | yes | no | no |  |  |
| `fullNameConventionCode` | property | yes | no | no |  |  |
| `isAutoSaveEnabled` | property | yes | no | yes | xrm-fake/xrm, xrm-fake/defaults | Configurable. |
| `isTrialOrganization` | property | no | no | no |  |  |
| `languageId` | property | yes | no | yes | xrm-fake/xrm, xrm-fake/defaults, form-runtime/command, form-runtime/form-entry, form-runtime/ordering | Configurable (`organizationLanguageId`). |
| `organizationExpiryDate` | property | no | no | no |  |  |
| `organizationId` | property | yes | no | no |  |  |
| `uniqueName` | property | yes | no | yes | xrm-fake/xrm, xrm-fake/defaults | Fixed `org`. |
| `useSkypeProtocol` | property | yes | no | no |  |  |

### Global context: userSettings

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/xrm-utility/getglobalcontext/usersettings>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `dateFormattingInfo` | property | yes | no | no |  | Date formatting in tests cannot follow user settings. |
| `defaultDashboardId` | property | yes | no | yes | xrm-fake/defaults |  |
| `isGuidedHelpEnabled` | property | yes | no | yes | xrm-fake/defaults |  |
| `isHighContrastEnabled` | property | yes | no | yes | xrm-fake/defaults |  |
| `isRTL` | property | yes | no | yes | xrm-fake/xrm, xrm-fake/defaults |  |
| `languageId` | property | yes | yes | yes | xrm-fake/xrm, xrm-fake/defaults, form-runtime/command, form-runtime/form-entry, form-runtime/ordering, i18n/units | The translator picks the user language. |
| `roles` | property | yes | no | yes | xrm-fake/xrm | Configurable. |
| `securityRolePrivileges` | property | yes | no | partial | xrm-fake/defaults | Always empty. |
| `securityRoles` (deprecated) | property | yes | no | no |  | Deprecated: use `roles`. Throws in the fake. |
| `transactionCurrency` | property | yes | no | yes | xrm-fake/xrm |  |
| `transactionCurrencyId` (deprecated) | property | yes | no | no |  | Deprecated: use `transactionCurrency`. |
| `userId` | property | yes | no | yes | xrm-fake/xrm |  |
| `userName` | property | yes | no | yes | xrm-fake/xrm, xrm-fake/defaults, form-runtime/form-entry |  |
| `getSecurityRolePrivilegesInfo` | method | no | no | no |  |  |
| `getTimeZoneOffsetMinutes` | method | yes | no | yes | xrm-fake/xrm, xrm-fake/defaults | Configurable. |

### Xrm.WebApi

Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/xrm-webapi>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `createRecord` | method | yes | yes | yes | xrm-fake/web-api, webapi/client, webapi/register | `IWebApiClient.create`. |
| `deleteRecord` | method | yes | yes | yes | xrm-fake/web-api, webapi/client, webapi/errors, webapi/register | `IWebApiClient.delete`. |
| `retrieveRecord` | method | yes | yes | yes | xrm-fake/web-api, xrm-fake/usage, webapi/client, webapi/errors, webapi/register | `$select` only. |
| `retrieveMultipleRecords` | method | yes | yes | partial | xrm-fake/web-api, webapi/client, webapi/details, webapi/register | Fake: `$select`, `$filter` with `eq`/`and`, `$top`; no `$expand`, `$orderby`, FetchXML or paging. The client builds richer queries than the fake answers. |
| `updateRecord` | method | yes | yes | yes | xrm-fake/web-api, webapi/client, webapi/details, webapi/register |  |
| `isAvailableOffline` | method | yes | no | partial | xrm-fake/web-api | Always false. |
| `online` | property | yes | no | yes | xrm-fake/web-api | Same object as `Xrm.WebApi`. |
| `offline` | property | yes | no | partial | xrm-fake/web-api | Same in-memory store as online. |
| `online.execute` | method | yes | no | no | xrm-fake/web-api | Rejects as unsupported: custom actions, functions and `$batch` cannot be tested with the fake. |
| `online.executeMultiple` | method | yes | no | no | xrm-fake/web-api | Rejects as unsupported. |

### Deprecated members (no longer in the reference)

Reference: <https://learn.microsoft.com/power-platform/important-changes-coming#some-client-apis-are-deprecated>

| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `Xrm.Page` (deprecated) | object | yes | no | no |  | Use `executionContext.getFormContext()`. Left out of the fake on purpose (throws). |
| `Xrm.Mobile.offline` (deprecated) | object | yes | no | no |  | Use `Xrm.WebApi.offline`. |
| `Xrm.Utility.alertDialog` (deprecated) | method | yes | no | no |  | Use `Xrm.Navigation.openAlertDialog`. |
| `Xrm.Utility.confirmDialog` (deprecated) | method | yes | no | no |  | Use `Xrm.Navigation.openConfirmDialog`. |
| `Xrm.Utility.openEntityForm` (deprecated) | method | yes | no | no |  | Use `Xrm.Navigation.openForm`. |
| `Xrm.Utility.openQuickCreate` (deprecated) | method | yes | no | no |  | Use `Xrm.Navigation.openForm`. |
| `Xrm.Utility.openWebResource` (deprecated) | method | yes | no | no |  | Use `Xrm.Navigation.openWebResource`. |
| `Xrm.Utility.isActivityType` (deprecated) | method | yes | no | no |  | Use `Xrm.Utility.getEntityMetadata`. |
| `context.getUserId / getUserName / getUserLcid / getUserRoles` (deprecated) | method | yes | no | no |  | Use `userSettings`. Throws in the fake. |
| `context.getOrgLcid / getOrgUniqueName / getIsAutoSaveEnabled` (deprecated) | method | yes | no | no |  | Use `organizationSettings`. |
| `context.getQueryStringParameters` (deprecated) | method | yes | no | no |  | Use `Xrm.Utility.getPageContext` or the form parameters. |
| `context.getTimeZoneOffsetMinutes` (deprecated) | method | yes | no | yes | xrm-fake/xrm, xrm-fake/defaults | Use `userSettings.getTimeZoneOffsetMinutes`. |
| `control.addOnKeyPress / removeOnKeyPress / fireOnKeyPress` (deprecated) | method | yes | no | no |  | No replacement. |
