// SPDX-License-Identifier: MIT
import { defineEntry, translationKey } from "@d365tools/i18n";

/** Message under the input while the limit is not reached. */
export const characterCounter_remaining = defineEntry<{ count: number }>(
  translationKey("characterCounter.remaining"),
  {
    en: "{count} characters left",
    de: "Noch {count} Zeichen frei",
  },
);

/** Message under the input when the text is longer than the limit. */
export const characterCounter_over = defineEntry<{ count: number }>(
  translationKey("characterCounter.over"),
  {
    en: "{count} characters too many",
    de: "{count} Zeichen zu viel",
  },
);

/** Accessible name of the text input. */
export const characterCounter_inputLabel = defineEntry(
  translationKey("characterCounter.inputLabel"),
  {
    en: "Text with character counter",
    de: "Text mit Zeichenzähler",
  },
);

/** Error code when the platform does not hand the control a container or the output callback. */
export const characterCounter_hostMissing = defineEntry(
  translationKey("characterCounter.hostMissing"),
  {
    en: "The control could not be started because the platform did not provide its container.",
    de: "Das Steuerelement konnte nicht gestartet werden, weil die Plattform keinen Container bereitgestellt hat.",
  },
);

/** All translations of the control, for the catalog. */
export const characterCounterMessages = [
  characterCounter_remaining,
  characterCounter_over,
  characterCounter_inputLabel,
  characterCounter_hostMissing,
] as const;
