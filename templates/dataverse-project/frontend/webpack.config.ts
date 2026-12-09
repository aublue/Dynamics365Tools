// SPDX-License-Identifier: MIT
import { createWebResourceConfig } from "@d365tools/webresource-build";
import type { Configuration } from "webpack";

/**
 * Build of the form web resources. Entry points (`forms/<table>/<Form>.entry.ts`) are found
 * automatically; do not add forms here. Run with `--mode development` for source maps.
 */
export default (_env: unknown, argv: { mode?: string }): Configuration =>
  createWebResourceConfig({
    root: import.meta.dirname,
    publisherPrefix: "acme",
    solutionFolder: "dist/Main/WebResources",
    mode: argv.mode === "development" ? "development" : "production",
  });
