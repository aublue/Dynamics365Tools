// SPDX-License-Identifier: MIT
import { translate, type ITranslator } from "@d365tools/i18n";
import {
  characterCounter_inputLabel,
  characterCounter_over,
  characterCounter_remaining,
} from "./messages.ts";
import { CounterTokens } from "./tokens.ts";

/** Limit used when the manifest property is empty or invalid. */
export const DEFAULT_LIMIT = 100;
/** The counter warns when at most this share of the limit is left. */
export const WARNING_SHARE = 0.1;

export type CounterLevel = "ok" | "warning" | "over";

/** What the view shows for a text. */
export interface CounterState {
  readonly length: number;
  readonly limit: number;
  /** Negative when the text is over the limit. */
  readonly remaining: number;
  readonly level: CounterLevel;
  /** Translated message under the input. */
  readonly message: string;
}

/** Counting and wording of the control. No DOM, no platform objects. */
export class CounterService {
  static readonly inject = [CounterTokens.Translator] as const;

  constructor(private readonly translator: ITranslator) {}

  /** The limit to use: the configured one when it is a positive whole number, else the default. */
  limitOf(configured: number | null): number {
    return configured !== null && Number.isInteger(configured) && configured > 0
      ? configured
      : DEFAULT_LIMIT;
  }

  /** Counts UTF-16 code units, like Dataverse does for the maximum length of a text column. */
  evaluate(text: string, limit: number): CounterState {
    const remaining = limit - text.length;
    const level = this.levelOf(remaining, limit);
    const message =
      level === "over"
        ? translate(this.translator, characterCounter_over, { count: -remaining })
        : translate(this.translator, characterCounter_remaining, { count: remaining });
    return { length: text.length, limit, remaining, level, message };
  }

  /** Accessible name of the input. */
  inputLabel(): string {
    return translate(this.translator, characterCounter_inputLabel);
  }

  private levelOf(remaining: number, limit: number): CounterLevel {
    if (remaining < 0) {
      return "over";
    }
    return remaining <= Math.floor(limit * WARNING_SHARE) ? "warning" : "ok";
  }
}
