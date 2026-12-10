// SPDX-License-Identifier: MIT
import { mergeConfig } from "vitest/config";
import { sharedConfig } from "../../../../vitest.shared.ts";

export default mergeConfig(sharedConfig, {
  test: { name: "@d365tools/validation", testTimeout: 60000, hookTimeout: 60000 },
});
