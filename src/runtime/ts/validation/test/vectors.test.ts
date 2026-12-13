// SPDX-License-Identifier: MIT
import { createCatalog, StaticLanguageProvider, Translator } from "@d365tools/i18n";
import { describe, expect, it } from "vitest";
import { createValidator } from "../src/index.ts";
import { validationMessages } from "../src/form/index.ts";
import { checkVectorCases, checkVectorMessages, vectorCatalogEntries } from "../src/testing.ts";
import { readVectorFile } from "./bundle-support.ts";
import { vectorRules } from "./vectors/vector.rules.ts";
import { vectorTexts } from "./vectors/vector.texts.ts";

const file = readVectorFile("vector.json");

describe("shared vectors against the source rules", () => {
  const validator = createValidator([vectorRules]);

  it("pass every case", () => {
    expect(checkVectorCases(file, (table, record) => validator.validate(table, record))).toEqual(
      [],
    );
  });

  it("produce the expected texts with the built-in and the custom messages", () => {
    const catalog = createCatalog([...validationMessages, ...vectorCatalogEntries(file)]);
    const translator = new Translator(catalog, new StaticLanguageProvider("en"));

    expect(checkVectorMessages(file, translator)).toEqual([]);
  });

  it("list the same custom texts as the text module of the rules", () => {
    const fromFile = vectorCatalogEntries(file).map(({ key, texts }) => ({ key, texts }));

    expect(fromFile).toEqual(vectorTexts.map(({ key, texts }) => ({ key, texts })));
  });
});
