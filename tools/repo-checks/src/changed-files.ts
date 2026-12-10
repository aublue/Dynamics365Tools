// SPDX-License-Identifier: AGPL-3.0-only
import { execFile } from "node:child_process";

/** Runs `git <args>` in the repository and resolves to stdout. Rejects on a non-zero exit. */
export type GitRunner = (args: readonly string[]) => Promise<string>;

export type Env = Readonly<Record<string, string | undefined>>;

const MAX_OUTPUT_BYTES = 64_000_000;

export const MUTATE_BASE_ENV = "MUTATE_BASE";

/** Creates a {@link GitRunner} that executes the real `git` binary in `cwd`. */
export function gitRunner(cwd: string): GitRunner {
  return (args) =>
    new Promise<string>((resolve, reject) => {
      execFile("git", [...args], { cwd, maxBuffer: MAX_OUTPUT_BYTES }, (error, stdout) => {
        if (error === null) {
          resolve(stdout);
        } else {
          reject(new Error(`git ${args.join(" ")}: ${error.message}`));
        }
      });
    });
}

/** Splits newline separated git output into trimmed, non-empty paths. */
export function parseNameList(output: string): string[] {
  return output
    .split("\n")
    .map((line) => line.trim())
    .filter((line) => line !== "");
}

export async function refExists(git: GitRunner, ref: string): Promise<boolean> {
  try {
    await git(["rev-parse", "--verify", "--quiet", `${ref}^{commit}`]);
    return true;
  } catch {
    return false;
  }
}

/** True when `MUTATE_BASE` is set but empty, which requests a full run over all files. */
export function isFullRun(env: Env): boolean {
  return env[MUTATE_BASE_ENV] === "";
}

/**
 * Base ref to compare against: a non-empty `MUTATE_BASE`, else `origin/main` when it exists, else
 * `main`. An empty `MUTATE_BASE` means a full run, see {@link isFullRun}.
 */
export async function resolveBase(git: GitRunner, env: Env): Promise<string> {
  const override = env[MUTATE_BASE_ENV];
  if (override !== undefined && override !== "") {
    return override;
  }
  return (await refExists(git, "origin/main")) ? "origin/main" : "main";
}

/**
 * All files added, copied, modified or renamed since the merge base with the base ref, plus
 * uncommitted tracked changes and untracked (not ignored) files. Paths are repo-relative and sorted.
 * With an empty `MUTATE_BASE` every tracked and untracked (not ignored) file is returned.
 */
export async function listChangedFiles(git: GitRunner, env: Env): Promise<string[]> {
  if (isFullRun(env)) {
    return listAllFiles(git);
  }
  const base = await resolveBase(git, env);
  const [committed, uncommitted, untracked] = await Promise.all([
    git(["diff", "--name-only", "--diff-filter=ACMR", `${base}...HEAD`]),
    git(["diff", "--name-only", "--diff-filter=ACMR", "HEAD"]),
    git(["ls-files", "--others", "--exclude-standard"]),
  ]);
  const all = new Set([committed, uncommitted, untracked].flatMap(parseNameList));
  return [...all].sort();
}

async function listAllFiles(git: GitRunner): Promise<string[]> {
  const [tracked, untracked] = await Promise.all([
    git(["ls-files"]),
    git(["ls-files", "--others", "--exclude-standard"]),
  ]);
  return [...new Set([tracked, untracked].flatMap(parseNameList))].sort();
}

const MUTABLE_TS = /^(?:src|tools|templates)\/.+\.ts$/;
const EXCLUDED_TS =
  /(?:\.d\.ts|\.test\.ts)$|(?:^|\/)vitest\.(?:config|shared)\.ts$|(?:^|\/)(?:tests?|generated|node_modules)\//;

/** Whether a repo-relative path is hand-written TypeScript production code subject to mutation. */
export function isMutableTypeScript(path: string): boolean {
  return MUTABLE_TS.test(path) && !EXCLUDED_TS.test(path);
}

export function filterMutableTypeScript(paths: readonly string[]): string[] {
  return paths.filter(isMutableTypeScript);
}
