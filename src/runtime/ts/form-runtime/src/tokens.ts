// SPDX-License-Identifier: MIT
import { createToken } from "@d365tools/di";
import type { ITranslator } from "@d365tools/i18n";
import type { IFieldWriter } from "./field-writer.ts";
import { LoggerToken } from "@d365tools/logging";

/** Built-in dependency tokens available to form scripts, commands and services. */
export const Tokens = {
  /** Same token object as `LoggerToken` of `@d365tools/logging`. */
  Logger: LoggerToken,
  /** Form context of the form instance (form scripts only). */
  FormContext: createToken<Xrm.FormContext>("FormContext"),
  /** Execution context of the initial OnLoad event (form scripts only). */
  ExecutionContext: createToken<Xrm.Events.EventContext>("ExecutionContext"),
  Translator: createToken<ITranslator>("Translator"),
  /** The platform `Xrm.WebApi`, looked up on first use. */
  WebApi: createToken<Xrm.WebApi>("WebApi"),
  UserSettings: createToken<Xrm.UserSettings>("UserSettings"),
  /** Sets a column value and raises its OnChange event (form scripts only). */
  FieldWriter: createToken<IFieldWriter>("FieldWriter"),
  /** Primary control passed to a command: form context, grid control or nothing (commands only). */
  PrimaryControl: createToken<unknown>("PrimaryControl"),
} as const;
