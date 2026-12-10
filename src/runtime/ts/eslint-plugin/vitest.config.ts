// SPDX-License-Identifier: MIT
import { mergeConfig } from "vitest/config";
import { sharedConfig } from "../../../../vitest.shared.ts";

export default mergeConfig(sharedConfig, { test: { name: "@d365tools/eslint-plugin" } });
