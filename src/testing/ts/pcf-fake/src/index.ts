// SPDX-License-Identifier: MIT
export { PcfFakeError, type RecordedCall } from "./errors.ts";
export { FakeMode, type ModeSpec } from "./mode.ts";
export { DEFAULT_USER_ID, FakeUserSettings, type UserSettingsSpec } from "./user-settings.ts";
export { FakeResources, parseResx } from "./resources.ts";
export { DEFAULT_PRECISION, FakeFormatting } from "./formatting.ts";
export { FakeUtils } from "./utils.ts";
export { FakeNavigation } from "./navigation.ts";
export { FakeClient, FakeCopilot, FakeDevice, FakeFactory, type ClientSpec } from "./platform.ts";
export { FakeContextWebApi } from "./web-api.ts";
export {
  dateTimeProperty,
  decimalProperty,
  lookupProperty,
  optionSetProperty,
  stringProperty,
  twoOptionsProperty,
  wholeNumberProperty,
  type LookupOptions,
  type PropertyOptions,
} from "./properties.ts";
export {
  FakeDataSet,
  dataSetProperty,
  type DataSetColumnSpec,
  type DataSetOptions,
  type DataSetRow,
} from "./dataset.ts";
export { InputsBuilder, inputsFor, type KeysOfType } from "./inputs.ts";
export { createContext, type ContextOptions, type FakeContext } from "./context.ts";
export {
  ControlHarness,
  UPDATED,
  renderControl,
  type ControlConstructor,
  type RenderOptions,
} from "./harness.ts";
