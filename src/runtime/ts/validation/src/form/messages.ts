// SPDX-License-Identifier: MIT
import { defineEntry } from "@d365tools/i18n";
import { ValidationKeys } from "../core/keys.ts";

// The .NET ValidationTextCatalog holds the same texts; the shared test vectors check both sides.

/** A value is missing. */
export const validation_required = defineEntry(ValidationKeys.required, {
  en: "Enter a value.",
  de: "Geben Sie einen Wert ein.",
});

/** A text is too long. */
export const validation_maxLength = defineEntry<{ readonly max: number }>(
  ValidationKeys.maxLength,
  {
    en: "Enter at most {max} characters.",
    de: "Geben Sie höchstens {max} Zeichen ein.",
  },
);

/** A number is outside its range. */
export const validation_range = defineEntry<{ readonly min: number; readonly max: number }>(
  ValidationKeys.range,
  {
    en: "Enter a value from {min} to {max}.",
    de: "Geben Sie einen Wert von {min} bis {max} ein.",
  },
);

/** A number is too small. */
export const validation_min = defineEntry<{ readonly min: number }>(ValidationKeys.min, {
  en: "Enter a value of at least {min}.",
  de: "Geben Sie einen Wert von mindestens {min} ein.",
});

/** A number is too large. */
export const validation_max = defineEntry<{ readonly max: number }>(ValidationKeys.max, {
  en: "Enter a value of at most {max}.",
  de: "Geben Sie einen Wert von höchstens {max} ein.",
});

/** A text does not have the expected format. */
export const validation_pattern = defineEntry(ValidationKeys.pattern, {
  en: "The value does not have the expected format.",
  de: "Der Wert hat nicht das erwartete Format.",
});

/** Texts of the built-in rules. Add them to the `translations` of a form entry. */
export const validationMessages = [
  validation_required,
  validation_maxLength,
  validation_range,
  validation_min,
  validation_max,
  validation_pattern,
] as const;
