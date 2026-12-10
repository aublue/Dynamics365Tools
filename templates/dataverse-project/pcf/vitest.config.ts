// SPDX-License-Identifier: MIT
import { mergeConfig } from "vitest/config";
import { sharedConfig } from "../../../vitest.shared.ts";

export default mergeConfig(sharedConfig, {
  test: {
    name: "@d365tools/template-pcf",
    environment: "happy-dom",
    testTimeout: 60000,
    hookTimeout: 60000,
    coverage: { include: ["*/**/*.ts"], exclude: ["**/generated/**", "test/**", "*.config.ts"] },
  },
});
