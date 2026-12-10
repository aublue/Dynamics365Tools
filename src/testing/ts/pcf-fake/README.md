# @d365tools/pcf-fake

In-memory fake of the PCF context (`ComponentFramework.Context<TInputs>`) and a harness that drives a
control's lifecycle in unit tests with Vitest. Designed from the public type definitions
(`@types/powerapps-component-framework`, version 1.3.18).

License: MIT. Tests need `"types": ["xrm", "powerapps-component-framework"]` and `lib` with `DOM`
(the fake imports `@d365tools/xrm-fake` for its Web API store).

## Running a control

```ts
import { inputsFor, renderControl } from "@d365tools/pcf-fake";
import type { IInputs, IOutputs } from "../MyControl/generated/ManifestTypes.d.ts";

const harness = renderControl<IInputs, IOutputs>(
  MyControl,
  inputsFor<IInputs>().singleLine("value", "abc").wholeNumber("maxLength", 10),
  { userSettings: { languageId: 1031 }, strings: { greeting: "Hallo" } },
);
// init and the first updateView have run.
harness.updateInputs((inputs) => inputs.singleLine("value", "abcd")); // updateView(["value"])
harness.resize(320, 200); // mode.allocatedWidth/Height, updateView(["layout"])
harness.updateMode({ isControlDisabled: true }); // updateView(["mode"])
harness.outputChanges; // getOutputs() captured at every notifyOutputChanged
harness.commitOutputs(); // writes outputs into the matching inputs and renders, like the platform
harness.destroy();
```

`inputsFor<IInputs>()` offers `singleLine`, `wholeNumber`, `decimal`, `twoOptions`, `optionSet`,
`dateTime`, `lookup`, `dataSet` and `set`. A method only accepts keys of `IInputs` whose type matches,
and the value must match the property type. The property factories (`stringProperty`, ...) take
`formatted`, `error`, `errorMessage`, `security`, `attributes` and `type` options.

## What the context offers

| Member         | Behaviour                                                                                                                                                        |
| -------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `parameters`   | The inputs you pass. Data sets support records, columns, selection, filter, linked entities and one page.                                                        |
| `mode`         | Plain fields (`isControlDisabled`, `isVisible`, `allocatedWidth/Height`, `label`); setter calls are recorded.                                                    |
| `userSettings` | `languageId` (default 1033), `userId`, `userName`, `isRTL`, `securityRoles`, time zone offset. Formatting info objects only when supplied.                       |
| `resources`    | `getString` from a map (see `parseResx`); an unknown id throws. `getResource` serves a file map.                                                                 |
| `formatting`   | `formatInteger`, `formatDecimal`, `formatCurrency`, `formatDateShort`, `formatDateLong`, `formatDateYearMonth` on `Intl`, dates in UTC. Others throw.            |
| `utils`        | Scripted `getEntityMetadata`, `hasEntityPrivilege` (exact match) and `lookupObjects`; every call is recorded.                                                    |
| `navigation`   | Recorder; confirm dialogs need scripted answers (`answerConfirmDialogs`) and reject without one.                                                                 |
| `factory`      | `requestRender` is counted (`renderRequests`); the popup service throws.                                                                                         |
| `webAPI`       | Native promises over the in-memory store of `xrm-fake` (`webAPI.store`: seed, inspect, fail the next call). Satisfies `IWebApiTransport` of `@d365tools/webapi`. |
| `client`       | Web client, online. `device` and `copilot` throw.                                                                                                                |

Everything outside the subset throws a `PcfFakeError`, so a test never passes by accident.
`updatedProperties` is `["parameters"]` for the first `updateView`; the harness uses `layout` and `mode`
for the cases it simulates.
