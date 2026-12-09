// SPDX-License-Identifier: MIT
import { normalizeLanguage } from "./language-chain.ts";
import type { TranslationKey } from "./translation-key.ts";
import type { TranslationParams } from "./value-formatter.ts";

/**
 * One translatable text with all its language variants. This is the shape the generator emits, one
 * individually exported constant per key, for example:
 *
 * ```ts
 * export const validation_required = defineEntry(translationKey("validation.required"), {
 *   en: "{field} is required.",
 *   de: "{field} ist ein Pflichtfeld.",
 * });
 * ```
 *
 * A bundle contains only the entries it imports, so unused keys are tree-shaken. The application
 * builds its catalog from the entries it needs with {@link createCatalog}.
 */
export interface TranslationEntry {
  readonly key: TranslationKey;
  /** Template by language tag (any case; `_` counts as `-`). */
  readonly texts: Readonly<Record<string, string>>;
}

/** The parameters of a text without placeholders. */
export type NoParams = Readonly<Record<string, never>>;

/**
 * An entry that knows the names of its placeholders at compile time. `params` never exists at run time;
 * it only carries the type. Pass the entry to `translate` to have the parameter names checked.
 */
export interface TypedEntry<P extends TranslationParams = NoParams> extends TranslationEntry {
  readonly params?: P;
}

/** Declares an entry. Pure, so bundlers can drop unused declarations. */
export function defineEntry<P extends TranslationParams = NoParams>(
  key: TranslationKey,
  texts: Readonly<Record<string, string>>,
): TypedEntry<P>;
export function defineEntry(
  key: TranslationKey,
  texts: Readonly<Record<string, string>>,
): TranslationEntry {
  return { key, texts };
}

/** Looks up a template for exactly one language (no fallback). */
export interface ITranslationCatalog {
  tryGetTemplate(language: string, key: TranslationKey): string | undefined;
}

/** Creates a catalog from entries. @throws RangeError when a language and key pair occurs twice. */
export function createCatalog(entries: Iterable<TranslationEntry>): ITranslationCatalog {
  const languages = new Map<string, Map<string, string>>();
  for (const entry of entries) {
    for (const [tag, template] of Object.entries(entry.texts)) {
      const language = normalizeLanguage(tag);
      const texts = languages.get(language) ?? new Map<string, string>();
      if (texts.has(entry.key)) {
        throw new RangeError(`Duplicate translation for ${entry.key} in ${language}.`);
      }
      texts.set(entry.key, template);
      languages.set(language, texts);
    }
  }
  return {
    tryGetTemplate: (language, key) => languages.get(normalizeLanguage(language))?.get(key),
  };
}
