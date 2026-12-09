// SPDX-License-Identifier: MIT
export type { TranslationKey } from "./translation-key.ts";
export { PUBLIC_KEY_PREFIX, isPublicKey, translationKey } from "./translation-key.ts";
export type { TranslationParams, TranslationValue } from "./value-formatter.ts";
export { formatValue } from "./value-formatter.ts";
export { formatTemplate } from "./template-formatter.ts";
export { buildLanguageChain, normalizeLanguage } from "./language-chain.ts";
export type { LanguageChain } from "./language-chain.ts";
export type { ITranslationCatalog, NoParams, TranslationEntry, TypedEntry } from "./catalog.ts";
export { createCatalog, defineEntry } from "./catalog.ts";
export type { ILanguageProvider } from "./language-provider.ts";
export {
  LCID_TAGS,
  StaticLanguageProvider,
  XrmLanguageProvider,
  languageFromLcid,
} from "./language-provider.ts";
export type {
  ITranslationDiagnostics,
  ITranslator,
  ParamsArgument,
  TranslatorOptions,
} from "./translator.ts";
export { Translator, translate, translateIn } from "./translator.ts";
