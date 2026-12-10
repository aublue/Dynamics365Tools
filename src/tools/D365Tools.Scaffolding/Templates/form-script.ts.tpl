// SPDX-License-Identifier: MIT
import { Tokens, type IOnLoad } from "@d365tools/form-runtime";
import type { ILogger } from "@d365tools/logging";
import type { %%Form%% } from "../../generated/earlybound/index.ts";

/** One task of the form. Add handlers by implementing the matching interface (IOnChange, IOnSave, ...). */
export class %%Name%%Script implements IOnLoad<%%Form%%> {
  static scriptName = "%%Name%%";
  static readonly inject = [Tokens.Logger] as const;

  constructor(readonly logger: ILogger) {}

  onLoad(): void {
    this.logger.debug("%%Name%% started.");
  }
}
