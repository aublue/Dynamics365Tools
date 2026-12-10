// SPDX-License-Identifier: MIT
import {
  defineEntry,
  translationKey,
  type ITranslator,
  type TranslationEntry,
} from "@d365tools/i18n";
import type { RecordSnapshot, ValidationFailure } from "./core/types.ts";
import type { ValidationResult } from "./core/validator.ts";

/**
 * Support for the shared validation test vectors (`tests/validation-vectors/*.json`), which the
 * TypeScript rules and the .NET host with Jint must both pass. Exported as
 * `@d365tools/validation/testing`; see the README of the vectors for the file format.
 */

/** One case: a record of `table` (or of the file's table) and the failures it must produce. */
export interface VectorCase {
  readonly description: string;
  readonly table?: string;
  readonly record: RecordSnapshot;
  /** Default true. */
  readonly known?: boolean;
  readonly expected: readonly ValidationFailure[];
}

/** One message: a key with placeholder values and its expected text per language. */
export interface VectorMessage {
  readonly key: string;
  readonly args: ValidationFailure["args"];
  readonly [language: string]: unknown;
}

/** A vector file. */
export interface VectorFile {
  readonly description: string;
  /** File name of the rules bundle in `generated/`. */
  readonly bundle: string;
  readonly table: string;
  /** Texts of custom keys, one hierarchical object per language. */
  readonly catalog: Readonly<Record<string, object>>;
  readonly cases: readonly VectorCase[];
  readonly messages: readonly VectorMessage[];
}

/** Languages every vector message is checked in. */
export const VECTOR_LANGUAGES = ["en", "de"] as const;

/** Validates a record of a table, as the code under test does it. */
export type ValidateFunction = (table: string, record: RecordSnapshot) => ValidationResult;

function same(actual: unknown, expected: unknown): boolean {
  return JSON.stringify(actual) === JSON.stringify(expected);
}

/** Runs every case; returns one line per case whose result differs. */
export function checkVectorCases(file: VectorFile, validate: ValidateFunction): string[] {
  return file.cases.flatMap((vector) => {
    const expected: ValidationResult = {
      known: vector.known ?? true,
      failures: vector.expected,
    };
    const actual = validate(vector.table ?? file.table, vector.record);
    const normalized = { known: actual.known, failures: actual.failures };
    return same(normalized, expected)
      ? []
      : [
          `${vector.description}: expected ${JSON.stringify(expected)}, got ${JSON.stringify(normalized)}`,
        ];
  });
}

function flatten(
  node: object,
  prefix: string,
  language: string,
  out: Map<string, Record<string, string>>,
): void {
  for (const [name, value] of Object.entries(node)) {
    const key = prefix === "" ? name : `${prefix}.${name}`;
    if (typeof value === "string") {
      out.set(key, { ...out.get(key), [language]: value });
    } else {
      flatten(value as object, key, language, out);
    }
  }
}

/** The custom texts of a vector file as translation entries. */
export function vectorCatalogEntries(file: VectorFile): TranslationEntry[] {
  const texts = new Map<string, Record<string, string>>();
  for (const [language, node] of Object.entries(file.catalog)) {
    flatten(node, "", language, texts);
  }
  return [...texts].map(([key, byLanguage]) => defineEntry(translationKey(key), byLanguage));
}

/** Translates every message in every language; returns one line per differing text. */
export function checkVectorMessages(file: VectorFile, translator: ITranslator): string[] {
  return file.messages.flatMap((message) =>
    VECTOR_LANGUAGES.flatMap((language) => {
      const actual = translator.translateIn(language, translationKey(message.key), message.args);
      return actual === message[language]
        ? []
        : [
            `${message.key} (${language}): expected "${String(message[language])}", got "${actual}"`,
          ];
    }),
  );
}
