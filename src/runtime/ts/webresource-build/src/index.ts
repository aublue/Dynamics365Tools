// SPDX-License-Identifier: MIT
export { DEFAULT_BUDGET_BYTES, createWebResourceConfig } from "./config.ts";
export type { WebResourceConfigOptions } from "./config.ts";
export { DEFAULT_ENTRIES_GLOB, discoverForms } from "./discovery.ts";
export { ENTRY_FUNCTION, ENTRY_SUFFIX, describeForm } from "./naming.ts";
export type { FormDescriptor } from "./naming.ts";
export { SCRIPT_SUFFIX } from "./form-assets.ts";
export { SUMMARY_FILE } from "./plugins.ts";
export type { RegistrationSummary, SummaryEntry } from "./plugins.ts";
export {
  DEFAULT_VALIDATION_BUDGET_BYTES,
  VALIDATION_BUNDLE_FILE,
  VALIDATION_BUNDLE_TARGET,
  VALIDATION_GLOBAL,
  ValidationBannerPlugin,
  ValidationBudgetPlugin,
  createValidationBundleConfig,
  validationBudgetMessage,
} from "./validation-bundle.ts";
export type { ValidationBundleOptions } from "./validation-bundle.ts";
export {
  PCF_ENTRY,
  PCF_MANIFEST,
  createPcfConfig,
  describeControl,
  discoverControls,
  registrationSnippet,
} from "./pcf-config.ts";
export type { PcfConfigOptions, PcfControl } from "./pcf-config.ts";
