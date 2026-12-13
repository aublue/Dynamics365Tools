// SPDX-License-Identifier: AGPL-3.0-only
import { mkdir, readdir, rm } from "node:fs/promises";
import { basename, join, sep } from "node:path";
import { clientApiCoverageStep } from "./client-api-coverage.ts";
import { complianceSteps } from "./compliance.ts";
import { assertDotnetCoverage } from "./coverage-gate.ts";
import { commandStep, type Step } from "./runner.ts";
import { TEST_PROJECT_SUFFIX } from "./stryker-net.ts";

export const DOTNET_COVERAGE_MINIMUM = 90;
const SOLUTION = "Dynamics365Tools.slnx";
const COVERAGE_ROOT = join("tests", "TestResults", "repo-checks");

const npm = (name: string, script: string): Step =>
  commandStep(name, "npm", ["run", "--silent", script]);

export interface TestProject {
  readonly name: string;
  /** Path of the project file relative to the repository root. */
  readonly path: string;
}

/** Folders that hold test projects: the repository tests and the tests of the project template. */
const TEST_ROOTS = ["tests", "templates"];
const IGNORED_SEGMENTS = new Set(["node_modules", "bin", "obj"]);

/**
 * Finds test projects (`*.Tests.csproj`) below `tests/` and `templates/`; other projects there are fixtures or
 * template sources.
 */
export async function findTestProjects(repoRoot: string): Promise<TestProject[]> {
  const found: TestProject[] = [];
  for (const folder of TEST_ROOTS) {
    const entries = await readdir(join(repoRoot, folder), {
      withFileTypes: true,
      recursive: true,
    }).catch(() => []);
    for (const entry of entries) {
      const segments = entry.parentPath.split(sep);
      if (
        entry.isFile() &&
        entry.name.endsWith(TEST_PROJECT_SUFFIX) &&
        !segments.some((segment) => IGNORED_SEGMENTS.has(segment))
      ) {
        found.push({
          name: basename(entry.name, ".csproj"),
          path: join(entry.parentPath, entry.name),
        });
      }
    }
  }
  return found.sort((a, b) => a.name.localeCompare(b.name));
}

function fastSteps(): Step[] {
  return [
    npm("format:check", "format:check"),
    npm("lint", "lint"),
    npm("typecheck", "typecheck"),
    commandStep("ts tests", "npx", ["vitest", "run"]),
    commandStep("dotnet build", "dotnet", ["build", SOLUTION, "--nologo", "-v", "q"]),
    // Generated code must match its sources; runs after the build so the generator is compiled.
    npm("gen:check", "gen:check"),
    commandStep("dotnet test", "dotnet", ["test", SOLUTION, "--no-build", "--nologo", "-v", "q"]),
  ];
}

function dotnetCoverageSteps(repoRoot: string, projects: readonly TestProject[]): Step[] {
  const resultsRoot = join(repoRoot, COVERAGE_ROOT);
  const collect = (project: TestProject): Step =>
    commandStep(`dotnet coverage ${project.name}`, "dotnet", [
      "test",
      project.path,
      "--no-build",
      "--nologo",
      "-v",
      "q",
      "--collect:XPlat Code Coverage",
      "--results-directory",
      join(resultsRoot, project.name),
    ]);
  return [
    {
      name: "coverage cleanup",
      run: async () => {
        await rm(resultsRoot, { recursive: true, force: true });
        await mkdir(resultsRoot, { recursive: true });
        return "";
      },
    },
    ...projects.map(collect),
    {
      name: "dotnet coverage gate",
      run: () =>
        assertDotnetCoverage(
          resultsRoot,
          projects.map((project) => project.name),
          DOTNET_COVERAGE_MINIMUM,
        ),
    },
  ];
}

/** `fast`: formatting, lint, types, tests, build. `full` adds coverage gates and mutation. */
export async function buildPipeline(kind: "fast" | "full", repoRoot: string): Promise<Step[]> {
  if (kind === "fast") {
    return [...fastSteps(), ...complianceSteps(repoRoot), clientApiCoverageStep(repoRoot)];
  }
  const projects = await findTestProjects(repoRoot);
  const steps = fastSteps().filter((step) => step.name !== "dotnet test");
  steps[steps.findIndex((step) => step.name === "ts tests")] = npm("ts tests + coverage", "test");
  // The cheap compliance checks run before the slow coverage and mutation steps to fail early.
  return [
    ...steps,
    ...complianceSteps(repoRoot),
    clientApiCoverageStep(repoRoot),
    ...dotnetCoverageSteps(repoRoot, projects),
    npm("mutate:changed", "mutate:changed"),
  ];
}
