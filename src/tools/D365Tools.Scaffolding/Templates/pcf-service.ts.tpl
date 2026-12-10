// SPDX-License-Identifier: MIT
import { translate, type ITranslator } from "@d365tools/i18n";
import { %%Camel%%_summary } from "./messages.ts";
import { %%Name%%Tokens } from "./tokens.ts";

/** The logic and wording of the control. No DOM, no platform objects. */
export class %%Name%%Service {
  static readonly inject = [%%Name%%Tokens.Translator] as const;

  constructor(private readonly translator: ITranslator) {}

  /** The text shown for a value. Replace it with the logic of the control. */
  summarize(text: string): string {
    return translate(this.translator, %%Camel%%_summary, { count: text.length });
  }
}
