// SPDX-License-Identifier: MIT

/**
 * Shareable ESLint flat-config entry for form-script code, exported as
 * `@d365tools/form-runtime/eslint`.
 *
 * Handler lists name script methods without calling them (`on([...], this.updateDescription)`).
 * The loader binds every handler to its script, so `@typescript-eslint/unbound-method` is a false
 * positive there. The rule stays on everywhere else; this entry turns it off only for form-script
 * files.
 *
 * ```ts
 * import { formScriptLintConfig } from "@d365tools/form-runtime/eslint";
 * export default [...otherConfigs, formScriptLintConfig()];
 * ```
 */
export interface FormScriptLintConfig {
  readonly name: string;
  readonly files: string[];
  readonly rules: Record<string, "off">;
}

/** File globs of form scripts: `*.script.ts` files and the `form-scripts` folders. */
export const FORM_SCRIPT_FILES: readonly string[] = ["**/*.script.ts", "**/form-scripts/**/*.ts"];

/**
 * The override for form scripts. Pass `extraFiles` for further form-script locations, for example
 * the tests of a project that declares handler lists.
 */
export function formScriptLintConfig(extraFiles: readonly string[] = []): FormScriptLintConfig {
  return {
    name: "d365tools/form-scripts",
    files: [...FORM_SCRIPT_FILES, ...extraFiles],
    rules: { "@typescript-eslint/unbound-method": "off" },
  };
}
