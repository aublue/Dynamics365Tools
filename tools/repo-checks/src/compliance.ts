// SPDX-License-Identifier: AGPL-3.0-only
import { execFile } from "node:child_process";
import { join } from "node:path";
import { promisify } from "node:util";
import { collectNpm, collectNuget, readIfExists } from "./dependencies.ts";
import { checkDependencies, loadMatrix, type Dependency } from "./license-matrix.ts";
import type { Step } from "./runner.ts";
import { checkSpdx } from "./spdx.ts";
import { checkTsBoundary } from "./ts-boundary.ts";

const execFileAsync = promisify(execFile);

/** Tracked files of the repository, repo-relative with forward slashes. */
export async function trackedFiles(repoRoot: string): Promise<string[]> {
  const { stdout } = await execFileAsync("git", ["ls-files", "-z"], {
    cwd: repoRoot,
    maxBuffer: 64 * 1024 * 1024,
  });
  return stdout.split("\0").filter((file) => file !== "");
}

/** All third-party npm and NuGet dependencies of the repository (spikes excluded). */
export async function collectDependencies(
  repoRoot: string,
  files: readonly string[] | undefined,
  buildTooling: readonly string[],
): Promise<Dependency[]> {
  const tracked = files ?? (await trackedFiles(repoRoot));
  const lockFiles = tracked.filter(
    (f) => f.endsWith("/packages.lock.json") && !f.startsWith("spikes/"),
  );
  const npmLock = await readIfExists(join(repoRoot, "package-lock.json"));
  return [
    ...(npmLock === undefined ? [] : collectNpm(npmLock, buildTooling)),
    ...(await collectNuget(repoRoot, lockFiles)),
  ];
}

function reportFindings(what: string, findings: readonly string[]): string {
  if (findings.length > 0) {
    throw new Error(`${what}: ${String(findings.length)} finding(s)\n${findings.join("\n")}`);
  }
  return "";
}

async function checkAll(repoRoot: string): Promise<string[]> {
  const matrix = await loadMatrix(repoRoot);
  const dependencies = await collectDependencies(repoRoot, undefined, matrix.buildTooling);
  return checkDependencies(matrix, dependencies);
}

/** License, SPDX header and TypeScript boundary checks; part of `check:fast` and `check:full`. */
export function complianceSteps(repoRoot: string): Step[] {
  return [
    {
      name: "license check",
      run: async () => reportFindings("license check", await checkAll(repoRoot)),
    },
    {
      name: "spdx check",
      run: async () =>
        reportFindings("spdx check", await checkSpdx(repoRoot, await trackedFiles(repoRoot))),
    },
    {
      name: "ts boundary check",
      run: async () =>
        reportFindings(
          "ts boundary check",
          await checkTsBoundary(repoRoot, await trackedFiles(repoRoot)),
        ),
    },
  ];
}
