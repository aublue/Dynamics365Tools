// SPDX-License-Identifier: AGPL-3.0-only
import { spawn } from "node:child_process";
import { access, readdir, readFile, rm } from "node:fs/promises";
import { basename, dirname, join, posix } from "node:path";
import type { Step } from "./runner.ts";

/** Root of the per-project Stryker.NET output, relative to the repository root. */
export const STRYKER_NET_OUTPUT = "reports/mutation/net";
export const STRYKER_NET_CONFIG = "stryker-config.json";
export const STRYKER_NET_TARGET_FRAMEWORK = "net11.0";

/** Exclusions repeated on the command line, because `--mutate` replaces the configured list. */
const MUTATE_EXCLUSIONS = ["!**/*.g.cs", "!**/Generated/**", "!**/obj/**", "!**/bin/**"];
const IGNORED_DIRECTORIES = new Set(["bin", "obj", "node_modules", ".git"]);

/** A project file with the project files it references, all repository-relative with `/` separators. */
export interface ProjectInfo {
  readonly path: string;
  readonly references: readonly string[];
}

export interface MutationJob {
  readonly project: string;
  readonly testProjects: readonly string[];
  /** Changed files relative to the project directory. */
  readonly files: readonly string[];
}

export interface ReportProblem {
  readonly file: string;
  readonly line: number;
  readonly mutator: string;
  readonly status: string;
}

/** Changed `*.cs` file below `src/` that is hand-written production code. */
export function isMutableCsFile(file: string): boolean {
  const segments = file.split("/");
  return (
    segments[0] === "src" &&
    file.endsWith(".cs") &&
    !file.endsWith(".g.cs") &&
    !segments.includes("Generated") &&
    !segments.includes("Polyfills") &&
    !segments.includes("obj") &&
    !segments.includes("bin")
  );
}

/** The project whose directory is the nearest ancestor of `file`. */
export function ownerProject(file: string, projectPaths: readonly string[]): string | undefined {
  let best: string | undefined;
  for (const project of projectPaths) {
    const directory = posix.dirname(project);
    const isOwner = file.startsWith(`${directory}/`);
    if (isOwner && (best === undefined || directory.length > posix.dirname(best).length)) {
      best = project;
    }
  }
  return best;
}

/** Repository-relative paths of the `ProjectReference` items of a project file. */
export function parseProjectReferences(xml: string, projectPath: string): string[] {
  const matches = xml.matchAll(/<ProjectReference\s[^>]*?Include="([^"]+)"/g);
  return [...matches].map((match) =>
    posix.normalize(posix.join(posix.dirname(projectPath), (match[1] ?? "").replaceAll("\\", "/"))),
  );
}

/** Groups changed files by owning project and attaches the test projects that reference it. */
export function planMutationJobs(
  files: readonly string[],
  projects: readonly ProjectInfo[],
): MutationJob[] {
  const sources = projects.filter((project) => project.path.startsWith("src/"));
  const tests = projects.filter((project) => project.path.startsWith("tests/"));
  const grouped = new Map<string, string[]>();
  for (const file of files.filter(isMutableCsFile)) {
    const owner = ownerProject(
      file,
      sources.map((project) => project.path),
    );
    if (owner !== undefined) {
      const relative = posix.relative(posix.dirname(owner), file);
      grouped.set(owner, [...(grouped.get(owner) ?? []), relative]);
    }
  }
  return [...grouped.entries()].map(([project, changed]) => ({
    project,
    testProjects: tests.filter((test) => test.references.includes(project)).map((t) => t.path),
    files: changed,
  }));
}

/**
 * Stryker switches to solution mode when it finds a solution in the working directory, which forbids
 * `--test-project`. Runs therefore start in the directory of the first test project.
 */
export function strykerCwd(job: MutationJob, repoRoot: string): string {
  return join(repoRoot, dirname(job.testProjects[0] ?? job.project));
}

/** The exact `dotnet stryker` arguments for a job (paths are absolute because of the working directory). */
export function strykerArgs(job: MutationJob, repoRoot: string): string[] {
  const name = basename(job.project, ".csproj");
  const globs = [...job.files.map((file) => `**/${file}`), ...MUTATE_EXCLUSIONS];
  return [
    "dotnet-stryker",
    "-f",
    join(repoRoot, STRYKER_NET_CONFIG),
    "--project",
    basename(job.project),
    ...job.testProjects.slice(1).flatMap((test) => ["--test-project", join(repoRoot, test)]),
    "--target-framework",
    STRYKER_NET_TARGET_FRAMEWORK,
    "-O",
    join(repoRoot, STRYKER_NET_OUTPUT, name),
    ...globs.flatMap((glob) => ["--mutate", glob]),
  ];
}

interface RawMutant {
  readonly status?: string;
  readonly mutatorName?: string;
  readonly location?: { readonly start?: { readonly line?: number } };
}

/** Survived and NoCoverage mutants of a mutation-testing-elements report. */
export function findReportProblems(report: unknown): ReportProblem[] {
  const files = (report as { files?: Record<string, { mutants?: RawMutant[] }> }).files ?? {};
  return Object.entries(files).flatMap(([file, data]) =>
    (data.mutants ?? [])
      .filter((mutant) => mutant.status === "Survived" || mutant.status === "NoCoverage")
      .map((mutant) => ({
        file,
        line: mutant.location?.start?.line ?? 0,
        mutator: mutant.mutatorName ?? "unknown",
        status: mutant.status ?? "unknown",
      })),
  );
}

const DISABLE_COMMENT = /\/\/\s*Stryker\s+disable\b(?<rest>.*)$/;
const REASON = /:\s*\S/;

/** Lines with a `// Stryker disable ...` comment that carries no `: reason`. */
export function findUnjustifiedDisables(file: string, content: string): string[] {
  return content.split("\n").flatMap((line, index) => {
    const rest = DISABLE_COMMENT.exec(line)?.groups?.["rest"];
    return rest !== undefined && !REASON.test(rest)
      ? [`${file}:${String(index + 1)}: "Stryker disable" needs a reason after a colon`]
      : [];
  });
}

export interface ExecResult {
  readonly code: number;
  readonly output: string;
}

export type Exec = (command: string, args: readonly string[], cwd: string) => Promise<ExecResult>;
export type Git = (args: readonly string[]) => Promise<string>;

export const execProcess: Exec = (command, args, cwd) =>
  new Promise((resolve, reject) => {
    const chunks: Buffer[] = [];
    const child = spawn(command, args, { cwd, stdio: ["ignore", "pipe", "pipe"] });
    child.stdout.on("data", (chunk: Buffer) => chunks.push(chunk));
    child.stderr.on("data", (chunk: Buffer) => chunks.push(chunk));
    child.on("error", reject);
    child.on("close", (code) => {
      resolve({ code: code ?? 1, output: Buffer.concat(chunks).toString("utf8") });
    });
  });

export function gitIn(repoRoot: string, exec: Exec = execProcess): Git {
  return async (args) => {
    const result = await exec("git", args, repoRoot);
    if (result.code !== 0) {
      throw new Error(`git ${args.join(" ")} failed:\n${result.output}`);
    }
    return result.output;
  };
}

/** Changed, staged and untracked `*.cs` files relative to `base`, repository-relative. */
export async function changedCsFiles(git: Git, base = "main"): Promise<string[]> {
  const outputs = await Promise.all([
    git(["diff", "--name-only", `${base}...HEAD`, "--", "*.cs"]),
    git(["diff", "--name-only", "HEAD", "--", "*.cs"]),
    git(["ls-files", "--others", "--exclude-standard", "--", "*.cs"]),
  ]);
  const files = outputs.flatMap((output) => output.split("\n")).filter((line) => line !== "");
  return [...new Set(files)].sort();
}

/** Reads every project file below `src/` and `tests/`. */
export async function loadProjects(repoRoot: string): Promise<ProjectInfo[]> {
  const projects: ProjectInfo[] = [];
  for (const top of ["src", "tests"]) {
    const entries = await readdir(join(repoRoot, top), { withFileTypes: true, recursive: true });
    for (const entry of entries) {
      const directory = entry.parentPath.slice(repoRoot.length).split(/[\\/]/);
      if (
        entry.isFile() &&
        entry.name.endsWith(".csproj") &&
        !directory.some((part) => IGNORED_DIRECTORIES.has(part))
      ) {
        const absolute = join(entry.parentPath, entry.name);
        const path = absolute.slice(repoRoot.length + 1).replaceAll("\\", "/");
        projects.push({
          path,
          references: parseProjectReferences(await readFile(absolute, "utf8"), path),
        });
      }
    }
  }
  return projects;
}

/** With an explicit `-O`, Stryker writes `<output>/reports/mutation-report.json` (no timestamp folder). */
async function readReport(outputDirectory: string): Promise<unknown> {
  const reportPath = join(outputDirectory, "reports", "mutation-report.json");
  const text = await readFile(reportPath, "utf8").catch(() => undefined);
  return text === undefined ? undefined : (JSON.parse(text) as unknown);
}

function describeProblems(project: string, problems: readonly ReportProblem[]): string {
  const lines = problems.map((p) => `  ${p.file}:${String(p.line)} ${p.mutator} ${p.status}`);
  return `${project}: ${String(problems.length)} mutant(s) not killed:\n${lines.join("\n")}`;
}

/** One check step for a job: disable-comment audit, Stryker run, report evaluation. */
export function mutationStep(job: MutationJob, repoRoot: string, exec: Exec = execProcess): Step {
  const name = basename(job.project, ".csproj");
  return {
    name: `mutate ${name}`,
    run: async () => {
      if (job.testProjects.length === 0) {
        throw new Error(`${job.project}: no test project under tests/ references it.`);
      }
      const sourceDirectory = join(repoRoot, dirname(job.project));
      const contents = await Promise.all(
        job.files.map(async (file) => readFile(join(sourceDirectory, file), "utf8")),
      );
      const unjustified = job.files.flatMap((file, i) =>
        findUnjustifiedDisables(posix.join(dirname(job.project), file), contents[i] ?? ""),
      );
      if (unjustified.length > 0) {
        throw new Error(unjustified.join("\n"));
      }
      const outputDirectory = join(repoRoot, STRYKER_NET_OUTPUT, name);
      await rm(outputDirectory, { recursive: true, force: true });
      const result = await exec("dotnet", strykerArgs(job, repoRoot), strykerCwd(job, repoRoot));
      const report = await readReport(outputDirectory);
      const problems = report === undefined ? [] : findReportProblems(report);
      if (problems.length > 0) {
        throw new Error(describeProblems(job.project, problems));
      }
      if (result.code !== 0) {
        throw new Error(
          `${job.project}: Stryker exited with code ${String(result.code)}\n${result.output}`,
        );
      }
      return `${job.project}: all mutants killed or ignored`;
    },
  };
}

async function exists(path: string): Promise<boolean> {
  return access(path).then(
    () => true,
    () => false,
  );
}

/** Steps that mutation-test the given changed files; empty when nothing mutable changed. */
export async function strykerNetSteps(
  repoRoot: string,
  changedFiles: readonly string[],
  exec: Exec = execProcess,
): Promise<Step[]> {
  const present: string[] = [];
  for (const file of changedFiles.filter(isMutableCsFile)) {
    if (await exists(join(repoRoot, file))) {
      present.push(file);
    }
  }
  const jobs = planMutationJobs(present, await loadProjects(repoRoot));
  return jobs.map((job) => mutationStep(job, repoRoot, exec));
}

/**
 * Registration entry for the `mutate:changed` runner: `matches` selects the files this engine owns,
 * `steps` builds the work for them.
 */
export const dotnetMutationEngine = {
  name: "stryker-net",
  matches: isMutableCsFile,
  steps: (repoRoot: string, files: readonly string[]): Promise<Step[]> =>
    strykerNetSteps(repoRoot, files),
};
