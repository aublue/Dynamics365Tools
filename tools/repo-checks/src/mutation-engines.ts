// SPDX-License-Identifier: AGPL-3.0-only
import { resolve } from "node:path";
import { gitRunner, listChangedFiles, type Env, type GitRunner } from "./changed-files.ts";
import { runStrykerNet } from "./stryker-net.ts";
import { runStrykerJs, type EngineOutcome } from "./stryker-js.ts";

/** A mutation testing engine for one language. It receives all changed files and picks its own. */
export interface MutationEngine {
  readonly name: string;
  readonly run: (root: string, changed: readonly string[]) => Promise<EngineOutcome>;
}

export const strykerJsEngine: MutationEngine = {
  name: "StrykerJS",
  run: (root, changed) => runStrykerJs(root, changed),
};

export const strykerNetEngine: MutationEngine = {
  name: "Stryker.NET",
  run: (root, changed) => runStrykerNet(root, changed),
};

/** Registered engines, run in order. */
export const mutationEngines: readonly MutationEngine[] = [strykerJsEngine, strykerNetEngine];

export interface MutateChangedOptions {
  readonly engines?: readonly MutationEngine[];
  readonly git?: GitRunner;
  readonly env?: Env;
  /** Monotonic clock in milliseconds. */
  readonly now?: () => number;
  readonly write: (text: string) => void;
}

async function runEngine(
  engine: MutationEngine,
  root: string,
  changed: readonly string[],
  now: () => number,
): Promise<{ ok: boolean; line: string }> {
  const start = now();
  const outcome = await engine.run(root, changed);
  const seconds = ((now() - start) / 1000).toFixed(1);
  const status = outcome.ok ? "OK" : "FAILED";
  return { ok: outcome.ok, line: `${status} ${engine.name} (${seconds} s): ${outcome.message}` };
}

/** Runs all engines on the changed files. Returns the process exit code. */
export async function runMutateChanged(
  rootPath: string,
  options: MutateChangedOptions,
): Promise<number> {
  const root = resolve(rootPath);
  const engines = options.engines ?? mutationEngines;
  const now = options.now ?? (() => performance.now());
  const git = options.git ?? gitRunner(root);
  const changed = await listChangedFiles(git, options.env ?? {});
  if (changed.length === 0) {
    options.write("mutate:changed: no changed files, nothing to mutate.");
    return 0;
  }
  let exit = 0;
  for (const engine of engines) {
    const result = await runEngine(engine, root, changed, now);
    options.write(result.line);
    exit = result.ok ? exit : 1;
  }
  return exit;
}
