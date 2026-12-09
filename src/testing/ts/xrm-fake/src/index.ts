// SPDX-License-Identifier: MIT
export { FakeAttribute } from "./attribute.ts";
export { FakeItemCollection } from "./collection.ts";
export {
  FakeControl,
  FakeControlBase,
  type ControlNotification,
  type LookupFilter,
  type LookupView,
} from "./control.ts";
export { FakeEntity, type SaveHandler } from "./entity.ts";
export { FormDataLoadState, FormType, SaveMode } from "./enums.ts";
export { XrmFakeError } from "./errors.ts";
export { FakeLoadEventArgs, FakePostSaveEventArgs, FakeSaveEventArgs } from "./event-args.ts";
export { FakeEventContext, type EventSource } from "./events.ts";
export {
  DEFAULT_ASYNC_TIMEOUT_MS,
  FakeData,
  FakeFormContext,
  createFormContext,
  type LoadResult,
  type SaveResult,
  type TriggerLoadOptions,
  type TriggerSaveOptions,
} from "./form-context.ts";
export { createGlobalContext } from "./global-context.ts";
export { FakeGridControl } from "./grid-control.ts";
export {
  FakeNavigation,
  FakeUtilityState,
  createUtility,
  type FakeUtility,
  type RecordedCall,
} from "./navigation.ts";
export {
  FakeProcessManager,
  createProcessManager,
  type FakeProcessFlow,
  type PreEventResult,
  type StageEventOptions,
  type StatusEventOptions,
} from "./process.ts";
export { XrmFakePromise } from "./promise.ts";
export type * from "./spec.ts";
export { FakeSection, FakeTab } from "./tab.ts";
export { FakeFormSelector, FakeUi, type FormNotification, type LoadHandler } from "./ui.ts";
export {
  DUPLICATE_RECORD,
  FakeWebApi,
  RECORD_NOT_FOUND,
  XrmWebApiError,
  type WebApiCall,
  type WebApiOperation,
} from "./web-api.ts";
export {
  createXrm,
  installXrm,
  type FakeXrm,
  type XrmFakeOptions,
  type XrmInstallation,
} from "./xrm.ts";
