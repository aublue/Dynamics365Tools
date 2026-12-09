// SPDX-License-Identifier: MIT
import { readdirSync, readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import {
  createCatalog,
  defineEntry,
  StaticLanguageProvider,
  translationKey,
  Translator,
  type TranslationEntry,
  type TranslationParams,
} from "../src/index.ts";

interface VectorCase {
  description: string;
  language: string | null;
  key: string;
  params: TranslationParams;
  expected: string;
}

interface VectorFile {
  catalog: Record<string, Record<string, unknown>>;
  cases: VectorCase[];
}

const directory = new URL("../../../../../tests/i18n-vectors/", import.meta.url);

/** Flattens hierarchical catalogs; only string leaves are texts. */
function flatten(node: Record<string, unknown>, prefix: string, out: Map<string, string>): void {
  for (const [name, value] of Object.entries(node)) {
    const path = prefix === "" ? name : `${prefix}.${name}`;
    if (typeof value === "string") {
      out.set(path, value);
    } else {
      flatten(value as Record<string, unknown>, path, out);
    }
  }
}

function toEntries(catalog: VectorFile["catalog"]): TranslationEntry[] {
  const byKey = new Map<string, Record<string, string>>();
  for (const [language, tree] of Object.entries(catalog)) {
    const texts = new Map<string, string>();
    flatten(tree, "", texts);
    for (const [key, text] of texts) {
      byKey.set(key, { ...byKey.get(key), [language]: text });
    }
  }
  return [...byKey].map(([key, texts]) => defineEntry(translationKey(key), texts));
}

const files = readdirSync(directory).filter((name) => name.endsWith(".json"));

describe("shared i18n vectors", () => {
  it("finds the vector files", () => {
    expect(files.length).toBeGreaterThanOrEqual(2);
  });

  for (const file of files) {
    const vectors = JSON.parse(readFileSync(new URL(file, directory), "utf8")) as VectorFile;
    const translator = new Translator(
      createCatalog(toEntries(vectors.catalog)),
      new StaticLanguageProvider(),
    );

    describe(file, () => {
      for (const testCase of vectors.cases) {
        it(testCase.description, () => {
          const actual = translator.translateIn(
            testCase.language,
            translationKey(testCase.key),
            testCase.params,
          );

          expect(actual).toBe(testCase.expected);
        });
      }
    });
  }
});
