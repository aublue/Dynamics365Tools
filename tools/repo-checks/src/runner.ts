// SPDX-License-Identifier: AGPL-3.0-only
import { spawn } from "node:child_process";

/** A named unit of work. `run` resolves to its output or rejects with the failure output. */
export interface Step {
  readonly name: string;
  readonly run: () => Promise<string>;
}

export interface StepResult {
  readonly name: string;
  readonly ok: boolean;
  readonly durationMs: number;
  readonly output?: string;
}

export interface RunResult {
  readonly steps: StepResult[];
}

/** Working folder and environment of a command; both default to those of the current process. */
export interface CommandOptions {
  readonly cwd?: string;
  readonly env?: NodeJS.ProcessEnv;
}

/** Runs a command with merged stdout/stderr; rejects with the captured output on a non-zero exit. */
export function commandStep(
  name: string,
  command: string,
  args: readonly string[],
  options: CommandOptions = {},
): Step {
  return {
    name,
    run: () =>
      new Promise<string>((resolve, reject) => {
        const chunks: Buffer[] = [];
        const child = spawn(command, args, { ...options, stdio: ["ignore", "pipe", "pipe"] });
        child.stdout.on("data", (chunk: Buffer) => chunks.push(chunk));
        child.stderr.on("data", (chunk: Buffer) => chunks.push(chunk));
        child.on("error", (error) => {
          reject(new Error(`${command}: ${error.message}`));
        });
        child.on("close", (code) => {
          const output = Buffer.concat(chunks).toString("utf8");
          if (code === 0) {
            resolve(output);
          } else {
            reject(
              new Error(output === "" ? `${command} exited with code ${String(code)}` : output),
            );
          }
        });
      }),
  };
}

async function runStep(step: Step): Promise<StepResult> {
  const start = performance.now();
  try {
    const output = await step.run();
    return { name: step.name, ok: true, durationMs: Math.round(performance.now() - start), output };
  } catch (error) {
    const output = error instanceof Error ? error.message : String(error);
    return {
      name: step.name,
      ok: false,
      durationMs: Math.round(performance.now() - start),
      output,
    };
  }
}

export interface RunOptions {
  /**
   * Keep running the remaining steps after a failure, for independent steps such as one mutation
   * run per project, so a single run reports every failure. The exit code is the same either way.
   */
  readonly continueOnFailure?: boolean;
}

/** Runs steps sequentially and, unless `continueOnFailure` is set, stops at the first failure. */
export async function runSteps(
  steps: readonly Step[],
  options: RunOptions = {},
): Promise<RunResult> {
  const results: StepResult[] = [];
  for (const step of steps) {
    const result = await runStep(step);
    results.push(result);
    if (!result.ok && options.continueOnFailure !== true) {
      break;
    }
  }
  return { steps: results };
}

/** Human-readable report: one summary line on success, only the failing steps' output on failure. */
export function formatText(result: RunResult, label: string): string {
  const failed = result.steps.filter((step) => !step.ok);
  if (failed.length > 0) {
    return failed
      .map((step) => `FAILED ${label}: step "${step.name}"\n${step.output ?? ""}`.trimEnd())
      .join("\n");
  }
  const total = result.steps.reduce((sum, step) => sum + step.durationMs, 0);
  return `OK ${label}: ${String(result.steps.length)} steps in ${(total / 1000).toFixed(1)} s`;
}

/** Machine-readable report; successful steps omit their output to stay compact. */
export function formatJson(result: RunResult): string {
  const steps = result.steps.map(({ name, ok, durationMs, output }) =>
    ok ? { name, ok, durationMs } : { name, ok, durationMs, output },
  );
  return JSON.stringify({ steps });
}

export function exitCode(result: RunResult): number {
  return result.steps.every((step) => step.ok) ? 0 : 1;
}
