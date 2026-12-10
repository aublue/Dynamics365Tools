// SPDX-License-Identifier: MIT

/**
 * Shareable ESLint flat-config entry for validation rules, exported as
 * `@d365tools/validation/eslint`.
 *
 * Rules run in the browser and, in plug-ins, through Jint on .NET. They must be deterministic and
 * free of side effects, and use only language features both engines treat alike. The entry forbids
 * the clock, random numbers, `Intl` and locale-dependent string functions, globals of the browser,
 * Node and the platform, imports of other packages, and regular expressions that Jint maps
 * differently (lookbehind, Unicode property escapes, `u`/`v`/`y`/`s`/`d` flags, `new RegExp`).
 *
 * ```ts
 * import { validationRulesLintConfig } from "@d365tools/validation/eslint";
 * export default [...otherConfigs, validationRulesLintConfig()]; // **\/*.rules.ts
 * ```
 */
export interface ValidationRulesLintConfig {
  readonly name: string;
  readonly files: string[];
  readonly rules: Record<string, ["error", ...unknown[]]>;
}

/** File globs of rule files: `*.rules.ts` and the entries of rules bundles. */
export const RULE_FILES: readonly string[] = ["**/*.rules.ts", "**/*.rules.entry.ts"];

/** Globals a rule must not touch: time, randomness, locale, I/O and the host environment. */
export const RESTRICTED_GLOBALS: readonly string[] = [
  "Date",
  "Intl",
  "globalThis",
  "window",
  "self",
  "document",
  "navigator",
  "location",
  "localStorage",
  "sessionStorage",
  "Xrm",
  "GetGlobalContext",
  "console",
  "fetch",
  "XMLHttpRequest",
  "setTimeout",
  "setInterval",
  "queueMicrotask",
  "requestAnimationFrame",
  "performance",
  "crypto",
  "process",
  "require",
  "eval",
  "Function",
  "WeakRef",
  "FinalizationRegistry",
  "SharedArrayBuffer",
  "Atomics",
];

const RESTRICTED_PROPERTIES = [
  { object: "Math", property: "random", message: "Rules must be deterministic." },
  { object: "Date", property: "now", message: "Rules must not read the clock." },
  ...["localeCompare", "normalize", "toLocaleString", "toLocaleLowerCase", "toLocaleUpperCase"].map(
    (property) => ({ property, message: "Locale-dependent functions differ between engines." }),
  ),
];

const RESTRICTED_SYNTAX = [
  { selector: "TSEnumDeclaration[const=true]", message: "Do not use const enum." },
  {
    selector: "Literal[regex.pattern=/\\(\\?<[=!]/]",
    message: "Lookbehind is not supported the same way by Jint.",
  },
  {
    selector: "Literal[regex.pattern=/\\\\[pP]\\{/]",
    message: "Unicode property escapes are not supported by Jint.",
  },
  {
    selector: "Literal[regex.flags=/[uvysdg]/]",
    message: "Only the regular expression flags i and m are allowed in rules.",
  },
  {
    selector: "NewExpression[callee.name='RegExp'], CallExpression[callee.name='RegExp']",
    message: "Use regular expression literals, so every expression can be checked.",
  },
  { selector: ":function[async=true]", message: "Rules are synchronous." },
  { selector: "AwaitExpression", message: "Rules are synchronous." },
  { selector: "ThisExpression", message: "Rules are pure functions of the record." },
];

/**
 * The override for rule files. Pass `extraFiles` for further rule locations, for example the
 * sources of a package that bundles its rules.
 */
export function validationRulesLintConfig(
  extraFiles: readonly string[] = [],
): ValidationRulesLintConfig {
  return {
    name: "d365tools/validation-rules",
    files: [...RULE_FILES, ...extraFiles],
    rules: {
      "no-restricted-globals": ["error", ...RESTRICTED_GLOBALS],
      "no-restricted-properties": ["error", ...RESTRICTED_PROPERTIES],
      "no-restricted-syntax": ["error", ...RESTRICTED_SYNTAX],
      "no-restricted-imports": [
        "error",
        {
          patterns: [
            {
              regex: "^(?!\\.|@d365tools/validation$)",
              message: "Rules import only relative files and @d365tools/validation.",
              allowTypeImports: true,
            },
          ],
        },
      ],
    },
  };
}
