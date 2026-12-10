// SPDX-License-Identifier: MIT
import { createToken } from "@d365tools/di";
import type { ITranslator } from "@d365tools/i18n";

/** Dependency tokens of the control. The control class registers the platform values under them. */
export const %%Name%%Tokens = {
  Translator: createToken<ITranslator>("%%Name%%.Translator"),
} as const;
