// SPDX-License-Identifier: MIT
import { createPcfConfig } from "@d365tools/webresource-build";
import type { Configuration } from "webpack";

/**
 * Build of the PCF controls. Every folder with a `ControlManifest.Input.xml` is found automatically and
 * becomes `dist/<Control>/bundle.js`; do not add controls here. Run with `--mode development` for source
 * maps.
 */
export default (_env: unknown, argv: { mode?: string }): Configuration =>
  createPcfConfig({
    root: import.meta.dirname,
    mode: argv.mode === "development" ? "development" : "production",
  });
