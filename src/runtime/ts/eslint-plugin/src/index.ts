// SPDX-License-Identifier: MIT
import type { ESLint, Linter } from "eslint";
import { noParentDom } from "./rules/no-parent-dom.ts";
import { noStringAttributeAccess } from "./rules/no-string-attribute-access.ts";
import { noSyncXhr } from "./rules/no-sync-xhr.ts";
import { noXrmPage } from "./rules/no-xrm-page.ts";

const rules = {
  "no-string-attribute-access": noStringAttributeAccess,
  "no-xrm-page": noXrmPage,
  "no-sync-xhr": noSyncXhr,
  "no-parent-dom": noParentDom,
};

const plugin: ESLint.Plugin = { meta: { name: "@d365tools/eslint-plugin" }, rules };

/** Every rule of the plug-in as an error, keyed with the `@d365tools` prefix. */
const recommendedRules: Linter.RulesRecord = Object.fromEntries(
  Object.keys(rules).map((name) => [`@d365tools/${name}`, "error" as const]),
);

/** Flat config with the plug-in registered and all rules enabled. */
export const recommended: {
  readonly plugins: Record<string, ESLint.Plugin>;
  readonly rules: Linter.RulesRecord;
} = {
  plugins: { "@d365tools": plugin },
  rules: recommendedRules,
};

export { rules };
export default plugin;
