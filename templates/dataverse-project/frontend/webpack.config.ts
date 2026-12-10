// SPDX-License-Identifier: MIT
import {
  createValidationBundleConfig,
  createWebResourceConfig,
} from "@d365tools/webresource-build";
import type { Configuration } from "webpack";

/** Entry of the rules bundle that the plug-ins embed (`validation-rules.js`). */
export const VALIDATION_ENTRY = "validation/validation.rules.entry.ts";

/**
 * Build of the form web resources and of the validation rules bundle. Form entry points
 * (`forms/<table>/<Form>.entry.ts`) are found automatically; do not add forms here. The rules
 * bundle goes to `dist/validation`, where the plug-in project embeds it. Run with
 * `--mode development` for source maps and readable rules.
 */
export default (_env: unknown, argv: { mode?: string }): Configuration[] => {
  const mode = argv.mode === "development" ? "development" : "production";
  return [
    createWebResourceConfig({
      root: import.meta.dirname,
      publisherPrefix: "acme",
      solutionFolder: "dist/Main/WebResources",
      mode,
    }),
    createValidationBundleConfig({
      root: import.meta.dirname,
      entry: VALIDATION_ENTRY,
      outputFolder: "dist/validation",
      mode,
      banner: "SPDX-License-Identifier: MIT",
    }),
  ];
};
