// SPDX-License-Identifier: AGPL-3.0-only
import { globSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { pathToFileURL } from "node:url";
import { configDefaults, defineConfig, mergeConfig, type ViteUserConfig } from "vitest/config";
import workspace from "./vitest.config.ts";

/**
 * Test files that build a webpack bundle from the sources and compare it with the committed bundle
 * that the .NET tests run. They are left out of mutation runs: Stryker instruments the sources, so
 * the built bundle can never match the committed one, and the bundle runs in an isolated `vm`
 * realm where no mutant is ever active, so these tests cannot kill a mutant. The normal test runs
 * (check:fast, check:full) still execute them.
 */
export const BUNDLE_TEST_PATTERN = "test/**/*.bundle.test.ts";

const root = import.meta.dirname;
const patterns = (workspace.test?.projects ?? []).filter(
  (project): project is string => typeof project === "string",
);

async function withoutBundleTests(config: string): Promise<ViteUserConfig> {
  const path = resolve(root, config);
  const loaded = (await import(pathToFileURL(path).href)) as { default: ViteUserConfig };
  return mergeConfig(loaded.default, {
    test: { root: dirname(path), exclude: [...configDefaults.exclude, BUNDLE_TEST_PATTERN] },
  });
}

/** The workspace projects of vitest.config.ts, each without its bundle tests. StrykerJS uses this file. */
export default defineConfig({
  test: {
    projects: await Promise.all(globSync(patterns, { cwd: root }).map(withoutBundleTests)),
  },
});
