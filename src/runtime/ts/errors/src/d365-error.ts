// SPDX-License-Identifier: MIT
import type { TranslationKey, TranslationParams } from "@d365tools/i18n";

/**
 * An end-user error identified by its translation key, with placeholder values. The key is the stable
 * error code; logs and telemetry store key and params, never the translated text.
 */
export class D365Error {
  readonly key: TranslationKey;
  readonly params: TranslationParams;

  /** @throws RangeError when the key is empty. */
  constructor(key: TranslationKey, params: TranslationParams = {}) {
    if (key.length === 0) {
      throw new RangeError("An error needs a key.");
    }
    this.key = key;
    this.params = Object.freeze({ ...params });
  }

  /** The stable error code, which is the key. */
  get errorCode(): string {
    return this.key;
  }

  toString(): string {
    return this.errorCode;
  }
}

/**
 * Throwable carrier of a {@link D365Error}. `message` is the error code only; there is deliberately no
 * constructor taking free text. The user-facing text is produced with `formatErrorMessage` at the boundary.
 */
export class D365Exception extends Error {
  readonly error: D365Error;

  /** @param cause the original foreign error; its details belong in logs only */
  constructor(error: D365Error, cause?: unknown) {
    super(error.errorCode, cause === undefined ? undefined : { cause });
    this.name = "D365Exception";
    this.error = error;
  }

  get errorCode(): string {
    return this.error.errorCode;
  }
}
