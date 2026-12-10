// SPDX-License-Identifier: MIT
import { describe, expect, it } from "vitest";
import { FORM_SCRIPT_FILES, formScriptLintConfig } from "../src/eslint.ts";

describe("formScriptLintConfig", () => {
  it("turns unbound-method off for form script files only", () => {
    const config = formScriptLintConfig();

    expect(config.name).toBe("d365tools/form-scripts");
    expect(config.files).toEqual(["**/*.script.ts", "**/form-scripts/**/*.ts"]);
    expect(config.files).toEqual(FORM_SCRIPT_FILES);
    expect(config.rules).toEqual({ "@typescript-eslint/unbound-method": "off" });
  });

  it("adds further locations", () => {
    expect(formScriptLintConfig(["test/**/*.ts"]).files).toEqual([
      ...FORM_SCRIPT_FILES,
      "test/**/*.ts",
    ]);
  });
});
