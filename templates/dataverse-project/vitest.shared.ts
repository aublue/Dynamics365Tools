// SPDX-License-Identifier: MIT
import { defineConfig } from "vitest/config";

/** Shared Vitest settings of the project. Each workspace merges this, so the coverage gate applies per workspace. */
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
