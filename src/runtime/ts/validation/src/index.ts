// SPDX-License-Identifier: MIT
// The core: pure rules that also run in plug-ins through Jint. Nothing exported here may depend on
// another package, Xrm, the DOM or the clock. The form adapter is in `./form`.
export type {
  FailureArgument,
  FailureArguments,
  LookupValue,
  RecordSnapshot,
  Rule,
  SnapshotValue,
  ValidationFailure,
} from "./core/types.ts";
export type {
  ColumnKind,
  ColumnKinds,
  ColumnsOfType,
  RecordOf,
  TableDescriptor,
  ValueOfKind,
} from "./core/table.ts";
export { defineTable } from "./core/table.ts";
export type { MessageKey } from "./core/keys.ts";
export { ValidationKeys } from "./core/keys.ts";
export type { CrossFieldDefinition, RangeBounds, RuleOptions } from "./core/rules.ts";
export {
  all,
  crossField,
  failure,
  isEmpty,
  maxLength,
  pattern,
  range,
  required,
  when,
} from "./core/rules.ts";
export type { RuleSet, ValidationResult, Validator } from "./core/validator.ts";
export { createValidator, ruleSet } from "./core/validator.ts";
export type { JsonEntry, JsonValidationResult } from "./core/json-entry.ts";
export { JSON_CONTRACT_VERSION, createJsonEntry } from "./core/json-entry.ts";
