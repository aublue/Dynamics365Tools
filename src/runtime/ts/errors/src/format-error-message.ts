// SPDX-License-Identifier: MIT
import type { ITranslator } from "@d365tools/i18n";
import type { D365Error } from "./d365-error.ts";

function combine(text: string, errorCode: string): string {
  return text === errorCode ? errorCode : `${text} (${errorCode})`;
}

/**
 * Formats in the current user's language as `text (code)`, for example `Name is required. (validation.required)`.
 * When no translation exists the message is the error code alone.
 */
export function formatErrorMessage(translator: ITranslator, error: D365Error): string {
  return combine(translator.translate(error.key, error.params), error.errorCode);
}

/** Like {@link formatErrorMessage} in `language`; null or blank means the fallback language. */
export function formatErrorMessageIn(
  translator: ITranslator,
  language: string | null,
  error: D365Error,
): string {
  return combine(translator.translateIn(language, error.key, error.params), error.errorCode);
}
