// SPDX-License-Identifier: MIT
import { Linter } from "eslint";
import tseslint from "typescript-eslint";
import { describe, expect, it } from "vitest";
import { RULE_FILES, validationRulesLintConfig } from "../src/eslint.ts";

function lint(code: string): string[] {
  const linter = new Linter({ configType: "flat" });
  const config = validationRulesLintConfig();
  const messages = linter.verify(
    code,
    [
      {
        files: ["**/*.ts"],
        languageOptions: { parser: tseslint.parser, ecmaVersion: 2024, sourceType: "module" },
      },
      config,
    ],
    "account.rules.ts",
  );
  return messages.map((message) => message.ruleId ?? message.message);
}

describe("validationRulesLintConfig", () => {
  it("applies to rule files and further locations", () => {
    expect(validationRulesLintConfig().name).toBe("d365tools/validation-rules");
    expect(validationRulesLintConfig().files).toEqual(["**/*.rules.ts", "**/*.rules.entry.ts"]);
    expect(validationRulesLintConfig(["src/core/**/*.ts"]).files).toEqual([
      ...RULE_FILES,
      "src/core/**/*.ts",
    ]);
  });

  it("accepts pure rules", () => {
    const code = [
      'import { required, pattern } from "@d365tools/validation";',
      'import type { TranslationKey } from "@d365tools/i18n";',
      'import { Fields } from "./fields.ts";',
      "export const rules = [required(Fields.Name), pattern(Fields.Code, /^[A-Z]{2}-[0-9]+$/im)];",
      "export const limit = Math.max(1, 2) + Number.MAX_SAFE_INTEGER + Infinity;",
      "export type Key = TranslationKey;",
    ].join("\n");

    expect(lint(code)).toEqual([]);
  });

  it.each([
    ["Date.now();", "no-restricted-globals"],
    ["new Date();", "no-restricted-globals"],
    ["new Intl.Collator();", "no-restricted-globals"],
    ["console.log(1);", "no-restricted-globals"],
    ["Xrm.Page;", "no-restricted-globals"],
    ["globalThis.x = 1;", "no-restricted-globals"],
    ["setTimeout(f, 1);", "no-restricted-globals"],
    ["Math.random();", "no-restricted-properties"],
    ['"a".localeCompare("b");', "no-restricted-properties"],
    ['"a".normalize();', "no-restricted-properties"],
    ["(1).toLocaleString();", "no-restricted-properties"],
    ["/(?<=a)b/.test(x);", "no-restricted-syntax"],
    ["/(?<!a)b/.test(x);", "no-restricted-syntax"],
    ["/\\p{L}/.test(x);", "no-restricted-syntax"],
    ["/a/g.test(x);", "no-restricted-syntax"],
    ["/a/y.test(x);", "no-restricted-syntax"],
    ["/a/s.test(x);", "no-restricted-syntax"],
    ["/a/u.test(x);", "no-restricted-syntax"],
    ["/a/d.test(x);", "no-restricted-syntax"],
    ['new RegExp("a");', "no-restricted-syntax"],
    ['RegExp("a");', "no-restricted-syntax"],
    ["export async function f() {}", "no-restricted-syntax"],
    ["export const f = async () => 1;", "no-restricted-syntax"],
    ["export function f() { return this; }", "no-restricted-syntax"],
    ["enum E { A }\nexport const enum F { A }", "no-restricted-syntax"],
    ['import { x } from "lodash";', "no-restricted-imports"],
    ['import { x } from "@d365tools/i18n";', "no-restricted-imports"],
    ['import { x } from "@d365tools/validation/form";', "no-restricted-imports"],
  ])("rejects %s", (code, rule) => {
    expect(lint(`declare const x: string; declare const f: () => void;\n${code}`)).toContain(rule);
  });
});
