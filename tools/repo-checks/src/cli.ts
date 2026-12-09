// SPDX-License-Identifier: AGPL-3.0-only
import { buildPipeline } from "./pipelines.ts";
import { exitCode, formatJson, formatText, runSteps, type Step } from "./runner.ts";

export interface CliIo {
  readonly write: (text: string) => void;
}

/** Runs `<fast|full> [--json]` and returns the process exit code. A custom pipeline may be injected. */
export async function main(
  argv: readonly string[],
  repoRoot: string,
  io: CliIo,
  pipeline: (kind: "fast" | "full", root: string) => Promise<Step[]> = buildPipeline,
): Promise<number> {
  const kind = argv.find((arg) => !arg.startsWith("--"));
  if (kind !== "fast" && kind !== "full") {
    io.write("Usage: check <fast|full> [--json]");
    return 2;
  }
  const result = await runSteps(await pipeline(kind, repoRoot));
  io.write(argv.includes("--json") ? formatJson(result) : formatText(result, `check:${kind}`));
  return exitCode(result);
}
