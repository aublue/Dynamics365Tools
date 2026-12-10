// SPDX-License-Identifier: MIT
import { mergeConfig } from "vitest/config";
import { sharedConfig } from "../../../vitest.shared.ts";

export default mergeConfig(sharedConfig, {
  test: {
    name: "@d365tools/template-frontend",
    testTimeout: 60000,
    hookTimeout: 60000,
    coverage: { include: ["forms/**/*.ts", "services/**/*.ts", "validation/**/*.ts"] },
  },
});
