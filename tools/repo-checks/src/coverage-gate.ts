// SPDX-License-Identifier: AGPL-3.0-only
import { readdir, readFile } from "node:fs/promises";
import { join } from "node:path";
import { parseCobertura, percentage, type CoberturaSummary } from "./cobertura.ts";

export interface ProjectReport {
  readonly project: string;
  readonly summary: CoberturaSummary;
}

/** Returns one message per project whose line or branch coverage is below the minimum. */
export function checkThresholds(reports: readonly ProjectReport[], minimum: number): string[] {
  const failures: string[] = [];
  for (const { project, summary } of reports) {
    const line = percentage(summary.linesCovered, summary.linesValid);
    const branch = percentage(summary.branchesCovered, summary.branchesValid);
    if (line < minimum) {
      failures.push(`${project}: line coverage ${line.toFixed(1)} % is below ${String(minimum)} %`);
    }
    if (branch < minimum) {
      failures.push(
        `${project}: branch coverage ${branch.toFixed(1)} % is below ${String(minimum)} %`,
      );
    }
  }
  return failures;
}

async function findCoberturaFile(directory: string): Promise<string | undefined> {
  const entries = await readdir(directory, { withFileTypes: true, recursive: true }).catch(
    () => [],
  );
  const hit = entries.find((entry) => entry.isFile() && entry.name === "coverage.cobertura.xml");
  return hit === undefined ? undefined : join(hit.parentPath, hit.name);
}

/** Loads the Cobertura report produced for each project (`<resultsRoot>/<project>/**`). */
export async function loadReports(
  resultsRoot: string,
  projects: readonly string[],
): Promise<ProjectReport[]> {
  const reports: ProjectReport[] = [];
  for (const project of projects) {
    const file = await findCoberturaFile(join(resultsRoot, project));
    if (file === undefined) {
      throw new Error(
        `${project}: no coverage.cobertura.xml found (is coverlet.collector referenced?)`,
      );
    }
    // Stryker disable next-line StringLiteral: without an encoding readFile returns a Buffer, which the regular expressions of parseCobertura read as the same UTF-8 text
    reports.push({ project, summary: parseCobertura(await readFile(file, "utf8")) });
  }
  return reports;
}

/** Resolves with a summary, or throws listing all violations. */
export async function assertDotnetCoverage(
  resultsRoot: string,
  projects: readonly string[],
  minimum: number,
): Promise<string> {
  const reports = await loadReports(resultsRoot, projects);
  const failures = checkThresholds(reports, minimum);
  if (failures.length > 0) {
    throw new Error(failures.join("\n"));
  }
  return `${String(reports.length)} .NET test project(s) at or above ${String(minimum)} % line and branch coverage`;
}
