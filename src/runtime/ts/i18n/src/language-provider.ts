// SPDX-License-Identifier: MIT

/** Supplies the language of the current user. Called only when a text is produced. */
export interface ILanguageProvider {
  /** Returns a language tag such as `de-AT`; undefined or blank means the fallback language. */
  getLanguage(): string | undefined;
}

/** Minimal shape of the platform object this module reads. It is only touched inside `getLanguage`. */
interface XrmLike {
  readonly Utility?: {
    getGlobalContext?(): { userSettings?: { languageId?: number } } | undefined;
  };
}

/** Dataverse LCIDs to language tags. Unknown LCIDs yield no language, so the fallback applies. */
export const LCID_TAGS: Readonly<Record<number, string>> = {
  1031: "de",
  1033: "en",
  1036: "fr",
  1040: "it",
  1043: "nl",
  1046: "pt-BR",
  2057: "en-GB",
  2070: "pt-PT",
  3079: "de-AT",
  3082: "es",
};

/** Maps an LCID to a tag, or undefined when it is not in the table. */
export function languageFromLcid(lcid: number | undefined): string | undefined {
  return lcid === undefined ? undefined : LCID_TAGS[lcid];
}

/**
 * Reads `Xrm.Utility.getGlobalContext().userSettings.languageId` lazily on every call and maps it
 * with {@link languageFromLcid}. `Xrm` is looked up on `globalThis` only then, never at import time.
 * Returns undefined when `Xrm` is unavailable.
 */
export class XrmLanguageProvider implements ILanguageProvider {
  getLanguage(): string | undefined {
    const xrm = (globalThis as { Xrm?: XrmLike }).Xrm;
    return languageFromLcid(xrm?.Utility?.getGlobalContext?.()?.userSettings?.languageId);
  }
}

/** A provider with a fixed language, for tests, servers and tools. */
export class StaticLanguageProvider implements ILanguageProvider {
  private readonly language: string | undefined;

  constructor(language?: string) {
    this.language = language;
  }

  getLanguage(): string | undefined {
    return this.language;
  }
}
