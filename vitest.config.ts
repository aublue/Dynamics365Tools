// SPDX-License-Identifier: AGPL-3.0-only
import { defineConfig } from "vitest/config";

/** Editor/IDE entry point that discovers all workspace projects. Coverage runs per package. */
export default defineConfig({
  test: {
    projects: ["src/runtime/ts/*", "src/testing/ts/*", "tools/*"],
  },
});
