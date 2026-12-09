// SPDX-License-Identifier: MIT
import { defineEntry, translationKey } from "@d365tools/i18n";

/** Shown when the form scripts could not be started. */
export const formRuntime_loadFailed = defineEntry(translationKey("formRuntime.loadFailed"), {
  en: "The form scripts could not be started. Please contact your administrator.",
  de: "Die Formularskripte konnten nicht gestartet werden. Bitte wenden Sie sich an Ihren Administrator.",
});

/** Shown when a save was canceled because a form script failed. */
export const formRuntime_saveFailed = defineEntry(translationKey("formRuntime.saveFailed"), {
  en: "The record was not saved because a form script failed.",
  de: "Der Datensatz wurde nicht gespeichert, weil ein Formularskript fehlgeschlagen ist.",
});

/** Translations the runtime itself needs. */
export const runtimeMessages = [formRuntime_loadFailed, formRuntime_saveFailed] as const;

/** Keys of the log entries the runtime writes. The message is the key; details are in the context. */
export const LogKeys = {
  order: "formRuntime.order",
  handlerFailed: "formRuntime.handlerFailed",
  handlerSkipped: "formRuntime.handlerSkipped",
  elementMissing: "formRuntime.elementMissing",
  loadFailed: "formRuntime.loadFailed",
  saveCanceled: "formRuntime.saveCanceled",
  commandFailed: "formRuntime.commandFailed",
  saveSlow: "formRuntime.saveSlow",
  notificationFailed: "formRuntime.notificationFailed",
} as const;
