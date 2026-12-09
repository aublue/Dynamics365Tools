// SPDX-License-Identifier: AGPL-3.0-only
import { spawn } from "node:child_process";
import { mkdir, readFile, rm } from "node:fs/promises";
import { dirname, join } from "node:path";
import { filterMutableTypeScript } from "./changed-files.ts";

export const JS_REPORT_PATH = join("reports", "mutation", "js", "mutation.json");
const FAILING_STATUSES: ReadonlySet<string> = new Set(["Survived", "NoCoverage"]);

export interface MutantFailure {
  readonly file: string;
  readonly line: number;
  readonly mutator: string;
  readonly status: string;
}

interface ReportMutant {
  readonly mutatorName: string;
  readonly status: string;
  readonly location: { readonly start: { readonly line: number } };
}

export interface MutationReport {
  readonly files: Readonly<Record<string, { readonly mutants: readonly ReportMutant[] }>>;
}

/** Arguments for `stryker run` restricted to the given files. Configuration lives in stryker.config.json. */
export function buildStrykerArgs(files: readonly string[]): string[] {
  return ["stryker", "run", "--mutate", files.join(",")];
}

/** Survived and NoCoverage mutants are failures; Killed, Timeout, Ignored and error mutants are not. */
export function findFailures(report: MutationReport): MutantFailure[] {
  return Object.entries(report.files).flatMap(([file, entry]) =>
    entry.mutants
      .filter((mutant) => FAILING_STATUSES.has(mutant.status))
      .map((mutant) => ({
        file,
        line: mutant.location.start.line,
        mutator: mutant.mutatorName,
        status: mutant.status,
      })),
  );
}

export function parseReport(json: string): MutationReport {
  const parsed: unknown = JSON.parse(json);
  if (typeof parsed !== "object" || parsed === null || !("files" in parsed)) {
    throw new Error("Mutation report has no 'files' section.");
  }
  return parsed as MutationReport;
}

export function formatFailures(failures: readonly MutantFailure[]): string {
  const lines = failures.map((f) => `  ${f.file}:${String(f.line)} ${f.status} ${f.mutator}`);
  return [`${String(failures.length)} mutant(s) not killed:`, ...lines].join("\n");
}

const DISABLE = /\/\/\s*Stryker\s+disable\b(.*)$/;
const JUSTIFIED = /^\s+(?:next-line\s+)?[A-Za-z]+(?:\s*,\s*[A-Za-z]+)*\s*:\s*\S/;

/** Lines (1-based) carrying a `Stryker disable` comment that lacks a mutator list or a reason. */
export function findUnjustifiedDisables(source: string): number[] {
  const bad: number[] = [];
  source.split("\n").forEach((line, index) => {
    const match = DISABLE.exec(line);
    if (match !== null && !JUSTIFIED.test(match[1] ?? "")) {
      bad.push(index + 1);
    }
  });
  return bad;
}

export type ReadText = (path: string) => Promise<string>;

/** Scans files for unjustified disable comments; returns one message per offending line. */
export async function scanDisableComments(
  files: readonly string[],
  read: ReadText,
): Promise<string[]> {
  const found = await Promise.all(
    files.map(async (file) =>
      findUnjustifiedDisables(await read(file)).map(
        (line) =>
          `  ${file}:${String(line)} needs mutators and a reason: "// Stryker disable next-line <mutator>: <reason>"`,
      ),
    ),
  );
  return found.flat();
}

export interface CommandResult {
  readonly code: number;
  readonly output: string;
}

export type CommandExec = (
  command: string,
  args: readonly string[],
  cwd: string,
) => Promise<CommandResult>;

/** Runs a command and captures merged output without rejecting on a non-zero exit. */
export const execCapture: CommandExec = (command, args, cwd) =>
  new Promise((resolve) => {
    const chunks: Buffer[] = [];
    const child = spawn(command, args, { cwd, stdio: ["ignore", "pipe", "pipe"] });
    child.stdout.on("data", (chunk: Buffer) => chunks.push(chunk));
    child.stderr.on("data", (chunk: Buffer) => chunks.push(chunk));
    child.on("error", (error) => {
      resolve({ code: 127, output: error.message });
    });
    child.on("close", (code) => {
      resolve({ code: code ?? 1, output: Buffer.concat(chunks).toString("utf8") });
    });
  });

export interface EngineOutcome {
  readonly ok: boolean;
  readonly message: string;
}

export interface StrykerJsDeps {
  readonly exec: CommandExec;
  readonly read: ReadText;
}

export const defaultStrykerJsDeps: StrykerJsDeps = {
  exec: execCapture,
  read: (path) => readFile(path, "utf8"),
};

async function readReport(
  deps: StrykerJsDeps,
  reportPath: string,
  run: CommandResult,
): Promise<MutationReport | string> {
  try {
    return parseReport(await deps.read(reportPath));
  } catch {
    return `StrykerJS produced no usable report (exit ${String(run.code)}):\n${run.output}`;
  }
}

/** Mutation-tests the changed TypeScript files with StrykerJS and evaluates the JSON report. */
export async function runStrykerJs(
  root: string,
  changed: readonly string[],
  deps: StrykerJsDeps = defaultStrykerJsDeps,
): Promise<EngineOutcome> {
  const files = filterMutableTypeScript(changed);
  if (files.length === 0) {
    return { ok: true, message: "no changed TypeScript files" };
  }
  const bad = await scanDisableComments(
    files.map((file) => join(root, file)),
    deps.read,
  );
  if (bad.length > 0) {
    return { ok: false, message: ["Unjustified Stryker disable comments:", ...bad].join("\n") };
  }
  const reportPath = join(root, JS_REPORT_PATH);
  await rm(dirname(reportPath), { recursive: true, force: true });
  await mkdir(dirname(reportPath), { recursive: true });
  const run = await deps.exec("npx", ["--no-install", ...buildStrykerArgs(files)], root);
  const report = await readReport(deps, reportPath, run);
  if (typeof report === "string") {
    return { ok: false, message: report };
  }
  const failures = findFailures(report);
  return failures.length > 0
    ? { ok: false, message: formatFailures(failures) }
    : { ok: true, message: `${String(files.length)} file(s) tested, no surviving mutants` };
}
