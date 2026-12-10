// SPDX-License-Identifier: AGPL-3.0-only
import js from "@eslint/js";
import { defineConfig } from "eslint/config";
import { recommended } from "@d365tools/eslint-plugin";
import powerApps from "@microsoft/eslint-plugin-power-apps";
import tseslint from "typescript-eslint";
import { formScriptLintConfig } from "./src/runtime/ts/form-runtime/src/eslint.ts";
import { validationRulesLintConfig } from "./src/runtime/ts/validation/src/eslint.ts";

const powerAppsRules = Object.fromEntries(
  Object.keys(powerApps.configs.paCheckerHosted.rules).map((name) => [name, "error" as const]),
);

export default defineConfig(
  {
    // Lint only intended globs; ignore everything else (local rule files, worktrees, spikes, generated output).
    ignores: [
      "**/*",
      "!*.ts",
      "!src/**",
      "!templates/**",
      "!tools/**",
      "!scripts/**",
      "!tests/**",
      "tests/fixtures/solutions/**",
      "**/node_modules/**",
      "**/coverage/**",
      "**/dist/**",
      "**/generated/**",
      "**/bin/**",
      "**/obj/**",
      "**/StrykerOutput/**",
      "**/TestResults/**",
    ],
  },
  js.configs.recommended,
  tseslint.configs.strictTypeChecked,
  tseslint.configs.stylisticTypeChecked,
  {
    languageOptions: {
      parserOptions: { projectService: true, tsconfigRootDir: import.meta.dirname },
    },
    linterOptions: { reportUnusedDisableDirectives: "error" },
    rules: {
      complexity: ["error", 8],
      "no-console": "error",
      "no-restricted-syntax": [
        "error",
        { selector: "TSEnumDeclaration[const=true]", message: "Do not use const enum." },
      ],
    },
  },
  // Handler lists name unbound script methods; the runtime tests declare such lists too.
  formScriptLintConfig([
    "src/runtime/ts/form-runtime/test/**/*.ts",
    "src/runtime/ts/validation/src/form/validation-script.ts",
  ]),
  // Validation rules run in Jint too: deterministic, no globals, Jint-compatible regular expressions.
  validationRulesLintConfig(["src/runtime/ts/validation/src/core/**/*.ts"]),
  {
    // Client-side code (form scripts, web resources, PCF) must pass the Power Apps checker rules.
    files: ["src/runtime/ts/**/*.ts", "templates/**/frontend/**/*.ts"],
    ignores: ["**/test/**"],
    plugins: { "@microsoft/power-apps": powerApps },
    settings: { isPowerAppsCheckerHosted: false },
    rules: powerAppsRules,
  },
  {
    // Form scripts and client libraries: early-bound access and client API best practices.
    files: ["src/runtime/ts/**/*.ts", "templates/**/frontend/**/*.ts"],
    ignores: ["**/test/**", "src/runtime/ts/eslint-plugin/**"],
    plugins: recommended.plugins,
    rules: recommended.rules,
  },
);
