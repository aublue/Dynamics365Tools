// SPDX-License-Identifier: MIT

declare const keyBrand: unique symbol;

/** A dot-separated translation key such as `validation.required`. Create it with {@link translationKey}. */
export type TranslationKey = string & { readonly [keyBrand]: "TranslationKey" };

/** Prefix of keys that form a stable, public contract. */
export const PUBLIC_KEY_PREFIX = "public.";

/**
 * Creates a key. Generated code calls this once per key; application code never passes plain strings.
 * @throws RangeError when the value is empty or has an empty segment.
 */
export function translationKey(value: string): TranslationKey {
  if (value.split(".").some((segment) => segment.length === 0)) {
    throw new RangeError("A translation key needs non-empty, dot-separated segments.");
  }
  return value as TranslationKey;
}

/** Returns whether the key is part of the stable public contract. */
export function isPublicKey(key: TranslationKey): boolean {
  return key.startsWith(PUBLIC_KEY_PREFIX);
}
