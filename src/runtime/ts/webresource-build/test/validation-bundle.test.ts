// SPDX-License-Identifier: MIT
import { existsSync, readdirSync } from "node:fs";
import { join } from "node:path";
import { afterAll, describe, expect, it } from "vitest";
import {
  DEFAULT_VALIDATION_BUDGET_BYTES,
  VALIDATION_BUNDLE_FILE,
  VALIDATION_BUNDLE_TARGET,
  VALIDATION_GLOBAL,
  ValidationBudgetPlugin,
  createValidationBundleConfig,
  validationBudgetMessage,
  type ValidationBundleOptions,
} from "../src/index.ts";
import { build, createProject, errorMessages, load, read, removeProjects } from "./helpers.ts";

afterAll(removeProjects);

/** Uses syntax newer than ES2017 (optional chaining, `??`, an enum) that must be lowered. */
const RULES_SOURCE = `
enum Kind { Required = "validation.required" }
export interface Failure { key: string; field?: string }
export function check(record: { name?: string | null }): Failure[] {
  return record?.name ?? "" ? [] : [{ key: Kind.Required, field: "name" }];
}
`;

const ENTRY_SOURCE = `
import { check } from "./account.rules.ts";
export const validate = (table: string, json: string): string =>
  JSON.stringify({ table, failures: check(JSON.parse(json)) });
`;

function project(extra: Readonly<Record<string, string>> = {}): string {
  return createProject({
    "validation/account.rules.ts": RULES_SOURCE,
    "validation/validation.rules.entry.ts": ENTRY_SOURCE,
    ...extra,
  });
}

function options(
  root: string,
  extra: Partial<ValidationBundleOptions> = {},
): ValidationBundleOptions {
  return {
    root,
    entry: "validation/validation.rules.entry.ts",
    outputFolder: "out",
    mode: "production",
    ...extra,
  };
}

interface Api {
  validate(table: string, json: string): string;
}

describe("defaults", () => {
  it("name the bundle and its global, target ES2017 and budget 16 KB", () => {
    expect(VALIDATION_BUNDLE_FILE).toBe("validation-rules.js");
    expect(VALIDATION_GLOBAL).toBe("d365Validation");
    expect(VALIDATION_BUNDLE_TARGET).toBe("es2017");
    expect(DEFAULT_VALIDATION_BUDGET_BYTES).toBe(16 * 1024);
  });

  it("describe a bundle over budget", () => {
    expect(validationBudgetMessage("a.js", 20, 10)).toBe(
      "Validation bundle a.js is 20 bytes, over the budget of 10 bytes.",
    );
  });
});

describe("configuration", () => {
  it("is named and compiles only files ending in .ts or .js", () => {
    const config = createValidationBundleConfig(options("/project"));
    const rule = config.module?.rules?.[0] as { test: RegExp };

    expect(config.name).toBe("validation-rules");
    expect(rule.test.test("validation/a.rules.ts")).toBe(true);
    expect(rule.test.test("node_modules/@d365tools/validation/dist/index.js")).toBe(true);
    expect(rule.test.test("validation/a.rules.tsx")).toBe(false);
    expect(rule.test.test("validation/a.json")).toBe(false);
    expect(rule.test.test("validation/a.ts.map")).toBe(false);
    expect(rule.test.test("validation/ats")).toBe(false);
    expect(rule.test.test("validation/a.rs")).toBe(false);
  });

  it("lowers JavaScript modules (published packages) to the bundle target", async () => {
    const root = createProject({
      "validation/packaged.js": 'export const pick = (r) => r?.name ?? "none";\n',
      "validation/validation.rules.entry.ts": `
// @ts-expect-error -- a plain JavaScript module without types, like a dependency's dist file.
import { pick } from "./packaged.js";
export const validate = (_table: string, json: string): string => String(pick(JSON.parse(json)));
`,
    });

    const stats = await build(createValidationBundleConfig(options(root)));

    expect(errorMessages(stats)).toEqual([]);
    const code = read(root, "out", VALIDATION_BUNDLE_FILE);
    expect(code).not.toMatch(/\?\.|\?\?/);
    const api = load(code)[VALIDATION_GLOBAL] as Api;
    expect(api.validate("account", "{}")).toBe("none");
    expect(api.validate("account", "null")).toBe("none");
  });
});

describe("production build", () => {
  it("keeps dynamic imports in the one script", async () => {
    const root = project({
      "validation/validation.rules.entry.ts": `${ENTRY_SOURCE}
export const later = (): Promise<unknown> => import("./later.ts");
`,
      "validation/later.ts": "export const late = 1;\n",
    });

    const stats = await build(createValidationBundleConfig(options(root)));

    expect(errorMessages(stats)).toEqual([]);
    expect(readdirSync(join(root, "out"))).toEqual([VALIDATION_BUNDLE_FILE]);
    const api = load(read(root, "out", VALIDATION_BUNDLE_FILE))[VALIDATION_GLOBAL] as {
      later(): Promise<{ late: number }>;
    };
    await expect(api.later()).resolves.toEqual(expect.objectContaining({ late: 1 }));
  });

  it("produces one minified script that assigns the API to the global", async () => {
    const root = project();

    const stats = await build(createValidationBundleConfig(options(root)));

    expect(errorMessages(stats)).toEqual([]);
    expect(readdirSync(join(root, "out"))).toEqual([VALIDATION_BUNDLE_FILE]);
    const code = read(root, "out", VALIDATION_BUNDLE_FILE);
    expect(code.split("\n")).toHaveLength(1);
    expect(code).not.toMatch(/\?\.|\?\?|\bimport\b|\bexport\b|require\(|\/\/# sourceMappingURL/);
    const api = load(code)[VALIDATION_GLOBAL] as Api;
    expect(JSON.parse(api.validate("account", '{"name":null}'))).toEqual({
      table: "account",
      failures: [{ key: "validation.required", field: "name" }],
    });
    expect(JSON.parse(api.validate("account", '{"name":"x"}'))).toEqual({
      table: "account",
      failures: [],
    });
  });

  it("is deterministic", async () => {
    const first = project();
    const second = project();

    await build(createValidationBundleConfig(options(first)));
    await build(createValidationBundleConfig(options(second)));

    expect(read(first, "out", VALIDATION_BUNDLE_FILE)).toBe(
      read(second, "out", VALIDATION_BUNDLE_FILE),
    );
  });

  it("writes the banner as the first line and keeps no other comment", async () => {
    const root = project({
      "validation/account.rules.ts": `/*! keep me? */\n${RULES_SOURCE}`,
    });

    await build(
      createValidationBundleConfig(options(root, { banner: "SPDX-License-Identifier: MIT" })),
    );

    const code = read(root, "out", VALIDATION_BUNDLE_FILE);
    expect(code.startsWith("// SPDX-License-Identifier: MIT\n(")).toBe(true);
    expect(code).not.toContain("keep me");
  });

  it("uses the given file and global names", async () => {
    const root = project();

    await build(
      createValidationBundleConfig(
        options(root, { fileName: "rules.js", globalName: "acmeRules" }),
      ),
    );

    const sandbox = load(read(root, "out", "rules.js"));
    expect(Object.keys(sandbox)).toEqual(["acmeRules"]);
  });

  it("fails over budget", async () => {
    const root = project();
    await build(createValidationBundleConfig(options(root)));
    const size = read(root, "out", VALIDATION_BUNDLE_FILE).length;

    const stats = await build(createValidationBundleConfig(options(root, { budgetBytes: 10 })));

    expect(errorMessages(stats)).toEqual([
      validationBudgetMessage(VALIDATION_BUNDLE_FILE, size, 10),
    ]);
  });

  it("accepts a bundle of exactly the budget", async () => {
    const root = project();
    await build(createValidationBundleConfig(options(root)));
    const size = read(root, "out", VALIDATION_BUNDLE_FILE).length;

    const stats = await build(createValidationBundleConfig(options(root, { budgetBytes: size })));

    expect(errorMessages(stats)).toEqual([]);
  });
});

describe("ValidationBudgetPlugin", () => {
  it("ignores a file the build does not produce", async () => {
    const root = project();
    const config = createValidationBundleConfig(options(root));

    const stats = await build({
      ...config,
      plugins: [...(config.plugins ?? []), new ValidationBudgetPlugin("other.js", 0)],
    });

    expect(errorMessages(stats)).toEqual([]);
  });
});

describe("development build", () => {
  it("keeps the code readable, without source maps or budget", async () => {
    const root = project();

    const stats = await build(
      createValidationBundleConfig(options(root, { mode: "development", budgetBytes: 10 })),
    );

    expect(errorMessages(stats)).toEqual([]);
    const code = read(root, "out", VALIDATION_BUNDLE_FILE);
    expect(code.split("\n").length).toBeGreaterThan(10);
    expect(existsSync(join(root, "out", `${VALIDATION_BUNDLE_FILE}.map`))).toBe(false);
    expect(code).not.toContain("sourceMappingURL");
    expect(load(code)[VALIDATION_GLOBAL]).toBeDefined();
  });
});
