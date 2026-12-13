// SPDX-License-Identifier: MIT
import { fileURLToPath } from "node:url";
import { DEFAULT_VALIDATION_BUDGET_BYTES } from "@d365tools/webresource-build";
import { beforeAll, describe, expect, it } from "vitest";
import type { JsonEntry, JsonValidationResult } from "../src/index.ts";
import { checkVectorCases } from "../src/testing.ts";
import { buildBundle, committedBundle, loadBundle, readVectorFile } from "./bundle-support.ts";

const file = readVectorFile("vector.json");
const root = fileURLToPath(new URL("..", import.meta.url));

describe("shared vectors against the built bundle", () => {
  let code = "";
  let entry: JsonEntry | undefined;

  beforeAll(async () => {
    code = await buildBundle({
      root,
      entry: "test/vectors/vector.rules.entry.ts",
      fileName: file.bundle,
    });
    entry = loadBundle(code);
  });

  it("matches the committed bundle, so the .NET tests run the current rules", async () => {
    await expect(code).toMatchFileSnapshot(committedBundle(file.bundle));
  });

  it("is a bare ES2017 script that stays within the size budget", () => {
    expect(code.startsWith("// SPDX-License-Identifier: MIT\n")).toBe(true);
    expect(code).not.toMatch(/\b(import|export|require)\b|=>\s*\{?\s*import\(/);
    expect(code.length).toBeLessThan(DEFAULT_VALIDATION_BUDGET_BYTES);
  });

  it("passes every case through the JSON API", () => {
    const failures = checkVectorCases(file, (table, record) => {
      const text = entry?.validate(table, JSON.stringify(record)) ?? "";
      const result = JSON.parse(text) as JsonValidationResult;
      expect(result.version).toBe(1);
      expect(result.table).toBe(table);
      return result;
    });

    expect(failures).toEqual([]);
  });
});
