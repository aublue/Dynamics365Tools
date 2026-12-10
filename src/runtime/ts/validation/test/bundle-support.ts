// SPDX-License-Identifier: MIT
import { mkdtempSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { runInNewContext } from "node:vm";
import {
  createValidationBundleConfig,
  type ValidationBundleOptions,
} from "@d365tools/webresource-build";
import webpack from "webpack";
import type { JsonEntry } from "../src/index.ts";
import type { VectorFile } from "../src/testing.ts";

/** Banner of the committed bundles; the SPDX check requires it. */
export const BUNDLE_BANNER = "SPDX-License-Identifier: MIT";

/** The shared vectors and the committed bundles. */
export const VECTOR_DIRECTORY = new URL(
  "../../../../../tests/validation-vectors/",
  import.meta.url,
);

export function readVectorFile(name: string): VectorFile {
  return JSON.parse(readFileSync(new URL(name, VECTOR_DIRECTORY), "utf8")) as VectorFile;
}

/** Path of a committed bundle, for `toMatchFileSnapshot`. */
export function committedBundle(name: string): string {
  return new URL(`generated/${name}`, VECTOR_DIRECTORY).pathname;
}

/** Builds a rules bundle into a temporary folder and returns its text. */
export async function buildBundle(
  options: Omit<ValidationBundleOptions, "outputFolder" | "mode" | "banner">,
): Promise<string> {
  const output = mkdtempSync(join(tmpdir(), "validation-bundle-"));
  try {
    const config = createValidationBundleConfig({
      ...options,
      outputFolder: output,
      mode: "production",
      banner: BUNDLE_BANNER,
    });
    const errors = await new Promise<string[]>((resolve, reject) => {
      webpack(config, (error, stats) => {
        if (error instanceof Error || stats === undefined) {
          reject(error ?? new Error("no stats"));
        } else {
          resolve(stats.compilation.errors.map((problem) => problem.message));
        }
      });
    });
    if (errors.length > 0) {
      throw new Error(errors.join("\n"));
    }
    return readFileSync(join(output, options.fileName ?? "validation-rules.js"), "utf8");
  } finally {
    rmSync(output, { recursive: true, force: true });
  }
}

/**
 * Runs a bundle the way Jint does: a bare script in a fresh global scope with only the language
 * built-ins (no console, timers, DOM or module loader). Returns its global API.
 */
export function loadBundle(code: string): JsonEntry {
  const sandbox: Record<string, unknown> = {};
  runInNewContext(code, sandbox);
  return sandbox["d365Validation"] as JsonEntry;
}
