// SPDX-License-Identifier: MIT
import { defineEntry, translationKey } from "@d365tools/i18n";

// Stand-in for a generated text module of a project: the custom keys of the vector rules.

export const vector_amountTooHigh = defineEntry<{ readonly limit: number }>(
  translationKey("vector.amountTooHigh"),
  { en: "The amount must not exceed {limit}.", de: "Der Betrag darf {limit} nicht übersteigen." },
);

export const vector_codeTooLong = defineEntry<{ readonly max: number }>(
  translationKey("vector.codeTooLong"),
  { en: "The code has at most {max} characters.", de: "Der Code hat höchstens {max} Zeichen." },
);

export const vector_dueTooEarly = defineEntry(translationKey("vector.dueTooEarly"), {
  en: "The due date must not be before 2020.",
  de: "Das Fälligkeitsdatum darf nicht vor 2020 liegen.",
});

export const vectorTexts = [vector_amountTooHigh, vector_codeTooLong, vector_dueTooEarly] as const;
