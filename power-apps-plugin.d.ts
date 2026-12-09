// SPDX-License-Identifier: AGPL-3.0-only
declare module "@microsoft/eslint-plugin-power-apps" {
  import type { ESLint } from "eslint";

  const plugin: ESLint.Plugin & {
    configs: { paCheckerHosted: { rules: Record<string, string> } };
  };
  export default plugin;
}
