// SPDX-License-Identifier: MIT
import { createCatalog, StaticLanguageProvider, Translator } from "@d365tools/i18n";
import { describe, expect, it } from "vitest";
import {
  VECTOR_LANGUAGES,
  checkVectorCases,
  checkVectorMessages,
  vectorCatalogEntries,
  type VectorFile,
} from "../src/testing.ts";

const file: VectorFile = {
  description: "test",
  bundle: "x.js",
  table: "t",
  catalog: {
    en: { a: { b: "B {n}", c: "C" } },
    de: { a: { b: "B-de {n}" } },
  },
  cases: [
    { description: "default table", record: { x: 1 }, expected: [] },
    {
      description: "other table",
      table: "u",
      record: {},
      known: false,
      expected: [],
    },
  ],
  messages: [{ key: "a.b", args: { n: 2 }, en: "B 2", de: "B-de 2" }],
};

describe("checkVectorCases", () => {
  it("passes matching results and uses the case or file table", () => {
    const calls: string[] = [];

    const problems = checkVectorCases(file, (table) => {
      calls.push(table);
      return { known: table === "t", failures: [] };
    });

    expect(problems).toEqual([]);
    expect(calls).toEqual(["t", "u"]);
  });

  it("reports a differing result", () => {
    const problems = checkVectorCases(file, () => ({
      known: true,
      failures: [{ key: "k", args: {} }],
    }));

    expect(problems).toEqual([
      'default table: expected {"known":true,"failures":[]}, got {"known":true,"failures":[{"key":"k","args":{}}]}',
      'other table: expected {"known":false,"failures":[]}, got {"known":true,"failures":[{"key":"k","args":{}}]}',
    ]);
  });
});

describe("vector texts", () => {
  it("turns the catalog into entries per key", () => {
    expect(vectorCatalogEntries(file)).toEqual([
      expect.objectContaining({ key: "a.b", texts: { en: "B {n}", de: "B-de {n}" } }),
      expect.objectContaining({ key: "a.c", texts: { en: "C" } }),
    ]);
  });

  it("checks every message in every language", () => {
    const translator = new Translator(
      createCatalog(vectorCatalogEntries(file)),
      new StaticLanguageProvider(),
    );
    const wrong: VectorFile = {
      ...file,
      messages: [{ key: "a.b", args: { n: 2 }, en: "B 2", de: "falsch" }],
    };

    expect(VECTOR_LANGUAGES).toEqual(["en", "de"]);
    expect(checkVectorMessages(file, translator)).toEqual([]);
    expect(checkVectorMessages(wrong, translator)).toEqual([
      'a.b (de): expected "falsch", got "B-de 2"',
    ]);
  });
});
