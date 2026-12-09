// SPDX-License-Identifier: MIT
import { createToken } from "@d365tools/di";
import type { ITranslator } from "@d365tools/i18n";
import type { ILogger } from "@d365tools/logging";

/** Built-in dependency tokens available to form scripts, commands and services. */
export const Tokens = {
  Logger: createToken<ILogger>("Logger"),
  /** Form context of the form instance (form scripts only). */
  FormContext: createToken<Xrm.FormContext>("FormContext"),
  /** Execution context of the initial OnLoad event (form scripts only). */
  ExecutionContext: createToken<Xrm.Events.EventContext>("ExecutionContext"),
  Translator: createToken<ITranslator>("Translator"),
  /** The platform `Xrm.WebApi`, looked up on first use. */
  WebApi: createToken<Xrm.WebApi>("WebApi"),
  UserSettings: createToken<Xrm.UserSettings>("UserSettings"),
  /** Primary control passed to a command: form context, grid control or nothing (commands only). */
  PrimaryControl: createToken<unknown>("PrimaryControl"),
} as const;
