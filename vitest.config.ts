// SPDX-License-Identifier: AGPL-3.0-only
import { defineConfig } from "vitest/config";

/** Editor/IDE entry point that discovers all workspace projects (config files only, so stray files such as local rule files never match). Coverage runs per package. */
export default defineConfig({
  test: {
    projects: [
      "src/runtime/ts/*/vitest.config.ts",
      "src/testing/ts/*/vitest.config.ts",
      "tools/*/vitest.config.ts",
      "templates/dataverse-project/frontend/vitest.config.ts",
      "templates/dataverse-project/pcf/vitest.config.ts",
    ],
  },
});
