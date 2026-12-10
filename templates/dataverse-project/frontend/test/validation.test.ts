// SPDX-License-Identifier: MIT
import { mkdtempSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { runInNewContext } from "node:vm";
import { createCatalog, StaticLanguageProvider, Translator } from "@d365tools/i18n";
import { createValidator, type JsonEntry, type JsonValidationResult } from "@d365tools/validation";
import { validationMessages } from "@d365tools/validation/form";
import {
  checkVectorCases,
  checkVectorMessages,
  vectorCatalogEntries,
  type VectorFile,
} from "@d365tools/validation/testing";
import {
  DEFAULT_VALIDATION_BUDGET_BYTES,
  VALIDATION_BUNDLE_FILE,
  ValidationBannerPlugin,
} from "@d365tools/webresource-build";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import webpack, { type Configuration } from "webpack";
import { accountRules } from "../validation/account.rules.ts";
import { validate } from "../validation/validation.rules.entry.ts";
import createConfig from "../webpack.config.ts";

const vectors = new URL("../../../../tests/validation-vectors/", import.meta.url);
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

describe("account rules as built bundle", () => {
  const output = mkdtempSync(join(tmpdir(), "template-validation-"));
  let code = "";
  let entry: JsonEntry | undefined;

  beforeAll(async () => {
    const config = createConfig(undefined, { mode: "production" })[1];
    const target: Configuration = { ...config, output: { ...config?.output, path: output } };
    const errors = await new Promise<string[]>((resolve, reject) => {
      webpack(target, (error, stats) => {
        if (error instanceof Error || stats === undefined) {
          reject(error ?? new Error("no stats"));
        } else {
          resolve(stats.compilation.errors.map((problem) => problem.message));
        }
      });
    });
    expect(errors).toEqual([]);
    code = readFileSync(join(output, VALIDATION_BUNDLE_FILE), "utf8");
    // Jint offers the language built-ins only: no console, timers, DOM or module loader.
    const sandbox: Record<string, unknown> = {};
    runInNewContext(code, sandbox);
    entry = sandbox["d365Validation"] as JsonEntry;
  });

  afterAll(() => {
    rmSync(output, { recursive: true, force: true });
  });

  it("matches the bundle the .NET tests run", async () => {
    await expect(code).toMatchFileSnapshot(new URL(`generated/${file.bundle}`, vectors).pathname);
  });

  it("stays within the size budget", () => {
    expect(code.length).toBeLessThan(DEFAULT_VALIDATION_BUDGET_BYTES);
  });

  it("passes the shared vectors", () => {
    const failures = checkVectorCases(file, (table, record) =>
      parse(entry?.validate(table, JSON.stringify(record)) ?? ""),
    );

    expect(failures).toEqual([]);
  });
});
