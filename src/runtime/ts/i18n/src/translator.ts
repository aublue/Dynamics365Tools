// SPDX-License-Identifier: MIT
import type { ITranslationCatalog, NoParams, TypedEntry } from "./catalog.ts";
import type { ILanguageProvider } from "./language-provider.ts";
import { buildLanguageChain, normalizeLanguage } from "./language-chain.ts";
import { formatTemplate } from "./template-formatter.ts";
import type { TranslationKey } from "./translation-key.ts";
import type { TranslationParams } from "./value-formatter.ts";

/** Receives notifications about missing translations, for example to write them to a trace log. */
export interface ITranslationDiagnostics {
  /**
   * Called when the key is missing in the requested language and its base languages.
   * @param usedLanguage the fallback language that supplied the text, or null when the key itself was used
   */
  translationMissing(
    key: TranslationKey,
    requestedLanguage: string,
    usedLanguage: string | null,
  ): void;
}

/** Produces translated text. */
export interface ITranslator {
  /** Translates into the current user's language (resolved only now). */
  translate(key: TranslationKey, params?: TranslationParams): string;
  /** Translates into `language`; null or blank means the fallback language. */
  translateIn(language: string | null, key: TranslationKey, params?: TranslationParams): string;
}

/** Settings of a {@link Translator}. */
export interface TranslatorOptions {
  /** Defaults to `en`. */
  readonly fallbackLanguage?: string;
  readonly diagnostics?: ITranslationDiagnostics;
}

/** Looks up templates along requested language, base languages, fallback language, key itself. */
export class Translator implements ITranslator {
  private readonly fallback: string;
  private readonly diagnostics: ITranslationDiagnostics | undefined;

  constructor(
    private readonly catalog: ITranslationCatalog,
    private readonly languageProvider: ILanguageProvider,
    options: TranslatorOptions = {},
  ) {
    this.fallback = normalizeLanguage(options.fallbackLanguage ?? "en");
    if (this.fallback.length === 0) {
      throw new RangeError("The fallback language must not be blank.");
    }
    this.diagnostics = options.diagnostics;
  }

  translate(key: TranslationKey, params: TranslationParams = {}): string {
    return this.translateIn(this.languageProvider.getLanguage() ?? null, key, params);
  }

  translateIn(
    language: string | null,
    key: TranslationKey,
    params: TranslationParams = {},
  ): string {
    const requested = normalizeLanguage(language) || this.fallback;
    const chain = buildLanguageChain(requested, this.fallback);
    for (const [index, candidate] of chain.languages.entries()) {
      const template = this.catalog.tryGetTemplate(candidate, key);
      if (template !== undefined) {
        if (index >= chain.ownCount) {
          this.diagnostics?.translationMissing(key, requested, candidate);
        }
        return formatTemplate(template, params);
      }
    }
    this.diagnostics?.translationMissing(key, requested, null);
    return key;
  }
}

/** The trailing arguments of `translate`: required when the entry has placeholders. */
export type ParamsArgument<P> = string extends keyof P ? [params?: P] : [params: P];

/** Translates an entry into the current user's language; the placeholder names are checked at compile time. */
export function translate<P extends TranslationParams = NoParams>(
  translator: ITranslator,
  entry: TypedEntry<P>,
  ...args: ParamsArgument<P>
): string {
  return translator.translate(entry.key, args[0]);
}

/** Translates an entry into `language`; the placeholder names are checked at compile time. */
export function translateIn<P extends TranslationParams = NoParams>(
  translator: ITranslator,
  language: string | null,
  entry: TypedEntry<P>,
  ...args: ParamsArgument<P>
): string {
  return translator.translateIn(language, entry.key, args[0]);
}
