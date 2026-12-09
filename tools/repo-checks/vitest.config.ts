// SPDX-License-Identifier: AGPL-3.0-only
import { mergeConfig } from "vitest/config";
import { sharedConfig } from "../../vitest.shared.ts";

export default mergeConfig(sharedConfig, { test: { name: "@d365tools/repo-checks" } });
