// SPDX-License-Identifier: MIT

/** Trims the tag, turns underscores into hyphens and lower-cases it. Null and undefined become "". */
export function normalizeLanguage(language: string | null | undefined): string {
  return (language ?? "").trim().replaceAll("_", "-").toLowerCase();
}

/** The lookup order for a language and how many leading entries belong to the requested language itself. */
export interface LanguageChain {
  readonly languages: readonly string[];
  readonly ownCount: number;
}

/** Builds for example `de-at, de, en` from `de-at`; the fallback is appended unless already present. */
export function buildLanguageChain(requested: string, fallback: string): LanguageChain {
  const languages: string[] = [];
  let current = requested;
  while (current.length > 0) {
    languages.push(current);
    current = current.slice(0, Math.max(current.lastIndexOf("-"), 0));
  }
  const ownCount = languages.length;
  if (!languages.includes(fallback)) {
    languages.push(fallback);
  }
  return { languages, ownCount };
}
