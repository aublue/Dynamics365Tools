// SPDX-License-Identifier: AGPL-3.0-only
import { defineConfig } from "vitest/config";

/** Shared Vitest settings. Each package merges this so thresholds apply per package. */
export const sharedConfig = defineConfig({
  test: {
    include: ["test/**/*.test.ts"],
    coverage: {
      provider: "v8",
      include: ["src/**/*.ts"],
      exclude: ["**/generated/**"],
      reporter: ["text", "lcov"],
      thresholds: { lines: 90, branches: 90, functions: 90, statements: 90 },
    },
  },
});
