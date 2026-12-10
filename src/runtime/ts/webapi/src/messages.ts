// SPDX-License-Identifier: MIT
import { defineEntry, translationKey } from "@d365tools/i18n";

/** The requested record does not exist. */
export const webapi_notFound = defineEntry<{ table: string }>(translationKey("webapi.notFound"), {
  en: "The {table} record was not found.",
  de: "Der Datensatz der Tabelle {table} wurde nicht gefunden.",
});

/** A record with the same key already exists. */
export const webapi_duplicate = defineEntry<{ table: string }>(translationKey("webapi.duplicate"), {
  en: "A {table} record with the same key already exists.",
  de: "Ein Datensatz der Tabelle {table} mit demselben Schlüssel existiert bereits.",
});

/** The user lacks the privilege for the operation. */
export const webapi_accessDenied = defineEntry<{ table: string }>(
  translationKey("webapi.accessDenied"),
  {
    en: "You do not have permission to do this with {table} records.",
    de: "Sie haben keine Berechtigung für diese Aktion mit Datensätzen der Tabelle {table}.",
  },
);

/** The service protection limits were hit. */
export const webapi_throttled = defineEntry(translationKey("webapi.throttled"), {
  en: "Too many requests were sent. Please wait a moment and try again.",
  de: "Es wurden zu viele Anfragen gesendet. Bitte warten Sie einen Moment und versuchen Sie es erneut.",
});

/** The server rejected the request as invalid. */
export const webapi_invalidRequest = defineEntry<{ table: string }>(
  translationKey("webapi.invalidRequest"),
  {
    en: "The request for {table} was rejected as invalid.",
    de: "Die Anfrage für {table} wurde als ungültig abgelehnt.",
  },
);

/** The server failed. */
export const webapi_serverError = defineEntry(translationKey("webapi.serverError"), {
  en: "The server could not process the request. Please try again later.",
  de: "Der Server konnte die Anfrage nicht verarbeiten. Bitte versuchen Sie es später erneut.",
});

/** Anything else, including network failures. */
export const webapi_unexpected = defineEntry(translationKey("webapi.unexpected"), {
  en: "The request failed unexpectedly. Please contact your administrator.",
  de: "Die Anfrage ist unerwartet fehlgeschlagen. Bitte wenden Sie sich an Ihren Administrator.",
});

/** The calling code passed a value the client cannot turn into a request. */
export const webapi_invalidArgument = defineEntry<{ argument: string }>(
  translationKey("webapi.invalidArgument"),
  {
    en: "The request could not be built because of an invalid {argument}.",
    de: "Die Anfrage konnte wegen eines ungültigen Werts für {argument} nicht erstellt werden.",
  },
);

/** The server answered in a shape the client does not understand. */
export const webapi_invalidResponse = defineEntry(translationKey("webapi.invalidResponse"), {
  en: "The server answered with an unexpected response.",
  de: "Der Server hat mit einer unerwarteten Antwort geantwortet.",
});

/** Translations the client needs; add them to the application catalog. */
export const webApiMessages = [
  webapi_notFound,
  webapi_duplicate,
  webapi_accessDenied,
  webapi_throttled,
  webapi_invalidRequest,
  webapi_serverError,
  webapi_unexpected,
  webapi_invalidArgument,
  webapi_invalidResponse,
] as const;

/** Keys of the log entries the client writes. The message is the key; details are in the context. */
export const WebApiLogKeys = {
  requestFailed: "webapi.requestFailed",
} as const;
