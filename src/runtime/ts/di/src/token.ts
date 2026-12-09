// SPDX-License-Identifier: MIT
import type { Key, Token } from "./types.ts";

/** Creates a unique token. Two tokens with the same description are still distinct. */
export function createToken<T>(description: string): Token<T> {
  return Symbol(description) as Token<T>;
}

/** Technical, human-readable name of a key for diagnostics. */
export function keyName(key: Key<unknown>): string {
  return typeof key === "symbol" ? (key.description ?? "token") : key.name || "anonymous";
}
