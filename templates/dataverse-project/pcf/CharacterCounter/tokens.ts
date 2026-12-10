// SPDX-License-Identifier: MIT
import { createToken } from "@d365tools/di";
import type { ITranslator } from "@d365tools/i18n";
import type { ICounterView } from "./counter-view.ts";

/** Dependency tokens of the control. The control class registers the platform values under them. */
export const CounterTokens = {
  Translator: createToken<ITranslator>("CharacterCounter.Translator"),
  View: createToken<ICounterView>("CharacterCounter.View"),
  /** The platform's `notifyOutputChanged` callback. */
  NotifyOutputChanged: createToken<() => void>("CharacterCounter.NotifyOutputChanged"),
} as const;
