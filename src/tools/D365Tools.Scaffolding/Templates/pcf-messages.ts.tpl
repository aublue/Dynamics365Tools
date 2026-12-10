// SPDX-License-Identifier: MIT
import { defineEntry, translationKey } from "@d365tools/i18n";

/** Text the control shows for its value. */
export const %%Camel%%_summary = defineEntry<{ count: number }>(
  translationKey("%%Camel%%.summary"),
  {
    en: "The text has {count} characters",
    de: "Der Text hat {count} Zeichen",
  },
);

/** Error code when the platform does not hand the control a container. */
export const %%Camel%%_hostMissing = defineEntry(translationKey("%%Camel%%.hostMissing"), {
  en: "The control could not be started because the platform did not provide its container.",
  de: "Das Steuerelement konnte nicht gestartet werden, weil die Plattform keinen Container bereitgestellt hat.",
});

/** All translations of the control, for the catalog. */
export const %%Camel%%Messages = [%%Camel%%_summary, %%Camel%%_hostMissing] as const;
