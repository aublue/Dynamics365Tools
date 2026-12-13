// SPDX-License-Identifier: MIT
import { readFileSync } from "node:fs";
import { createCatalog, StaticLanguageProvider, Translator } from "@d365tools/i18n";
import { createValidator, type JsonValidationResult } from "@d365tools/validation";
import { validationMessages } from "@d365tools/validation/form";
import {
  checkVectorCases,
  checkVectorMessages,
  vectorCatalogEntries,
  type VectorFile,
} from "@d365tools/validation/testing";
import { VALIDATION_BUNDLE_FILE, ValidationBannerPlugin } from "@d365tools/webresource-build";
import { describe, expect, it } from "vitest";
import { accountRules } from "../validation/account.rules.ts";
import { validate } from "../validation/validation.rules.entry.ts";
import createConfig from "../webpack.config.ts";

const vectors = new URL("./vectors/", import.meta.url);
const file = JSON.parse(readFileSync(new URL("account.json", vectors), "utf8")) as VectorFile;

function parse(text: string): JsonValidationResult {
  return JSON.parse(text) as JsonValidationResult;
}

describe("account rules from source", () => {
  it("pass the shared vectors", () => {
    const validator = createValidator([accountRules]);

    expect(checkVectorCases(file, (table, record) => validator.validate(table, record))).toEqual(
      [],
    );
  });

  it("pass the shared vectors through the JSON entry", () => {
    expect(
      checkVectorCases(file, (table, record) => parse(validate(table, JSON.stringify(record)))),
    ).toEqual([]);
  });

  it("have the expected texts", () => {
    const catalog = createCatalog([...validationMessages, ...vectorCatalogEntries(file)]);

    expect(
      checkVectorMessages(file, new Translator(catalog, new StaticLanguageProvider())),
    ).toEqual([]);
  });
});

describe("validation bundle configuration", () => {
  it("writes the MIT license banner, as the SPDX check requires", () => {
    const [, config] = createConfig(undefined, { mode: "production" });

    expect(config?.plugins).toContainEqual(
      new ValidationBannerPlugin(VALIDATION_BUNDLE_FILE, "SPDX-License-Identifier: MIT"),
    );
  });
});
