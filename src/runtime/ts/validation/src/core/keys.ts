// SPDX-License-Identifier: MIT
import type { TranslationKey } from "@d365tools/i18n";

/**
 * Translation keys of the built-in rules. The texts are in `validationMessages`
 * (`@d365tools/validation/form`) and in the .NET `ValidationTextCatalog`; the shared test vectors
 * check that both say the same. The core declares the keys without importing the i18n runtime, so
 * the rules bundle stays free of other packages.
 */
export const ValidationKeys = {
  /** A value is missing. */
  required: "validation.required" as TranslationKey,
  /** A text is longer than `{max}` characters. */
  maxLength: "validation.maxLength" as TranslationKey,
  /** A number is outside `{min}` to `{max}`. */
  range: "validation.range" as TranslationKey,
  /** A number is below `{min}`. */
  min: "validation.min" as TranslationKey,
  /** A number is above `{max}`. */
  max: "validation.max" as TranslationKey,
  /** A text does not match the expected format. */
  pattern: "validation.pattern" as TranslationKey,
} as const;

/** A translation key, or a generated translation entry that carries one. */
export type MessageKey = TranslationKey | { readonly key: TranslationKey };

/** The key of a {@link MessageKey}. */
export function keyOf(message: MessageKey): string {
  return typeof message === "string" ? message : message.key;
}
