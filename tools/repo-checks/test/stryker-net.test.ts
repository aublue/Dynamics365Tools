// SPDX-License-Identifier: AGPL-3.0-only
import { mkdir, mkdtemp, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import {
  execProcess,
  findReportProblems,
  findUnjustifiedNetDisables,
  isMutableCsFile,
  loadProjects,
  mutationStep,
  ownerProject,
  parseProjectReferences,
  planMutationJobs,
  runStrykerNet,
  strykerArgs,
  strykerCwd,
  strykerNetSteps,
  type Exec,
  type MutationJob,
  type ProjectInfo,
} from "../src/stryker-net.ts";

const PROJECTS: ProjectInfo[] = [
  { path: "src/runtime/dotnet/A/A.csproj", references: [] },
  { path: "src/runtime/dotnet/A/Nested/N.csproj", references: [] },
  {
    path: "tests/runtime/A.Tests/A.Tests.csproj",
    references: ["src/runtime/dotnet/A/A.csproj"],
  },
];

describe("file selection", () => {
  it("accepts hand-written production sources only", () => {
    expect(isMutableCsFile("src/runtime/dotnet/A/Key.cs")).toBe(true);
    expect(isMutableCsFile("tests/x/KeyTests.cs")).toBe(false);
    expect(isMutableCsFile("src/a/Model.g.cs")).toBe(false);
    expect(isMutableCsFile("src/a/Generated/Model.cs")).toBe(false);
    expect(isMutableCsFile("src/runtime/dotnet/Shared/Polyfills/X.cs")).toBe(false);
    expect(isMutableCsFile("src/a/obj/X.cs")).toBe(false);
    expect(isMutableCsFile("src/a/bin/X.cs")).toBe(false);
    expect(isMutableCsFile("src/a/readme.md")).toBe(false);
  });

  it("maps a file to the nearest project", () => {
    const paths = PROJECTS.map((p) => p.path);
    expect(ownerProject("src/runtime/dotnet/A/Key.cs", paths)).toBe(paths[0]);
    expect(ownerProject("src/runtime/dotnet/A/Nested/Deep.cs", paths)).toBe(paths[1]);
    expect(ownerProject("src/other/Key.cs", paths)).toBeUndefined();
  });
});

describe("project references", () => {
  it("resolves relative references with either separator", () => {
    const xml = `<Project><ItemGroup>
      <ProjectReference Include="..\\..\\src\\A\\A.csproj" />
      <ProjectReference Condition="x" Include="../B/B.csproj"/>
    </ItemGroup></Project>`;
    expect(parseProjectReferences(xml, "tests/T/T.csproj")).toEqual([
      "src/A/A.csproj",
      "tests/B/B.csproj",
    ]);
  });

  it("returns nothing for projects without references", () => {
    expect(parseProjectReferences("<Project/>", "a/a.csproj")).toEqual([]);
  });
});

describe("planMutationJobs", () => {
  it("groups files per project and finds the test projects", () => {
    const jobs = planMutationJobs(
      [
        "src/runtime/dotnet/A/Key.cs",
        "src/runtime/dotnet/A/Sub/Other.cs",
        "src/runtime/dotnet/A/Nested/Deep.cs",
        "tests/runtime/A.Tests/KeyTests.cs",
        "src/unowned/X.cs",
      ],
      PROJECTS,
    );
    expect(jobs).toEqual([
      {
        project: "src/runtime/dotnet/A/A.csproj",
        testProjects: ["tests/runtime/A.Tests/A.Tests.csproj"],
        files: ["Key.cs", "Sub/Other.cs"],
      },
      { project: "src/runtime/dotnet/A/Nested/N.csproj", testProjects: [], files: ["Deep.cs"] },
    ]);
  });

  it("does not treat fixture projects below tests/ as test projects", () => {
    const jobs = planMutationJobs(
      ["src/runtime/dotnet/A/Key.cs"],
      [
        ...PROJECTS,
        {
          path: "tests/fixtures/Sample/Sample.Plugins.csproj",
          references: ["src/runtime/dotnet/A/A.csproj"],
        },
        { path: "src/other/Other.Tests.csproj", references: ["src/runtime/dotnet/A/A.csproj"] },
      ],
    );
    expect(jobs.map((job) => job.testProjects)).toEqual([["tests/runtime/A.Tests/A.Tests.csproj"]]);
  });

  it("returns no jobs when nothing mutable changed", () => {
    expect(planMutationJobs(["README.md"], PROJECTS)).toEqual([]);
  });
});

describe("strykerArgs", () => {
  const job: MutationJob = {
    project: "src/runtime/dotnet/A/A.csproj",
    testProjects: ["tests/A.Tests/A.Tests.csproj", "tests/B.Tests/B.Tests.csproj"],
    files: ["Key.cs"],
  };

  it("builds the command line with exclusions and fixed output", () => {
    const args = strykerArgs(job, "/r");
    expect(args.slice(0, 5)).toEqual([
      "dotnet-stryker",
      "-f",
      "/r/stryker-config.json",
      "--project",
      "A.csproj",
    ]);
    expect(args).toContain("net11.0");
    expect(args).toContain("/r/reports/mutation/net/A");
    expect(args.filter((a) => a === "--mutate")).toHaveLength(5);
    expect(args).toContain("**/Key.cs");
    expect(args).toContain("!**/Generated/**");
  });

  it("runs in the first test project and passes every test project explicitly", () => {
    expect(strykerCwd(job, "/r")).toBe("/r/tests/A.Tests");
    const args = strykerArgs(job, "/r");
    expect(args.filter((a) => a === "--test-project")).toHaveLength(2);
    expect(args).toContain("/r/tests/A.Tests/A.Tests.csproj");
    expect(args).toContain("/r/tests/B.Tests/B.Tests.csproj");
    expect(strykerCwd({ ...job, testProjects: [] }, "/r")).toBe("/r/src/runtime/dotnet/A");
  });
});

describe("findReportProblems", () => {
  const mutant = (status: string, mutatorName: string, line: number): object => ({
    status,
    mutatorName,
    location: { start: { line } },
  });

  it("reports survivors and uncovered mutants only", () => {
    const report = {
      files: {
        "A.cs": {
          mutants: [
            mutant("Killed", "Equality", 1),
            mutant("Survived", "Equality", 4),
            mutant("NoCoverage", "String", 7),
            mutant("Ignored", "Linq", 8),
            mutant("Timeout", "Linq", 9),
            mutant("CompileError", "Linq", 9),
          ],
        },
        "B.cs": { mutants: [] },
      },
    };
    expect(findReportProblems(report)).toEqual([
      { file: "A.cs", line: 4, mutator: "Equality", status: "Survived" },
      { file: "A.cs", line: 7, mutator: "String", status: "NoCoverage" },
    ]);
  });

  it("tolerates a report without files", () => {
    expect(findReportProblems({})).toEqual([]);
  });
});

describe("findUnjustifiedNetDisables", () => {
  it("requires a reason after a colon", () => {
    const source = [
      "// Stryker disable once Equality : value == max yields max either way",
      "// Stryker disable Equality",
      "// Stryker disable once all :",
      "// Stryker restore Equality",
      "var x = 1; // Stryker disable String: log text",
    ].join("\n");
    expect(findUnjustifiedNetDisables("A.cs", source)).toEqual([
      'A.cs:2: "Stryker disable" needs a reason after a colon',
      'A.cs:3: "Stryker disable" needs a reason after a colon',
    ]);
  });
});

describe("process helpers", () => {
  it("captures output and exit code", async () => {
    const ok = await execProcess("node", ["-e", "console.log('hi')"], process.cwd());
    expect(ok).toEqual({ code: 0, output: "hi\n" });
    const bad = await execProcess("node", ["-e", "console.error('no');process.exit(3)"], ".");
    expect(bad.code).toBe(3);
    await expect(execProcess("definitely-not-a-command", [], ".")).rejects.toThrow();
  });
});

describe("with a repository on disk", () => {
  let root = "";
  const job: MutationJob = {
    project: "src/A/A.csproj",
    testProjects: ["tests/A.Tests/A.Tests.csproj"],
    files: ["Key.cs"],
  };

  async function writeReport(statuses: string[]): Promise<void> {
    const dir = join(root, "reports", "mutation", "net", "A", "reports");
    await mkdir(dir, { recursive: true });
    const mutants = statuses.map((status) => ({
      status,
      mutatorName: "Equality",
      location: { start: { line: 3 } },
    }));
    await writeFile(
      join(dir, "mutation-report.json"),
      JSON.stringify({ files: { "Key.cs": { mutants } } }),
    );
  }

  beforeEach(async () => {
    root = await mkdtemp(join(tmpdir(), "stryker-net-"));
    await mkdir(join(root, "src", "A", "bin"), { recursive: true });
    await mkdir(join(root, "tests", "A.Tests"), { recursive: true });
    await writeFile(join(root, "src", "A", "A.csproj"), "<Project/>");
    await writeFile(join(root, "src", "A", "bin", "Ignored.csproj"), "<Project/>");
    await writeFile(join(root, "src", "A", "Key.cs"), "class Key {}\n");
    await writeFile(
      join(root, "tests", "A.Tests", "A.Tests.csproj"),
      '<Project><ItemGroup><ProjectReference Include="..\\..\\src\\A\\A.csproj" /></ItemGroup></Project>',
    );
  });

  afterEach(async () => {
    await rm(root, { recursive: true, force: true });
  });

  it("loads projects but skips build output", async () => {
    const projects = await loadProjects(root);
    expect(projects.map((p) => p.path)).toEqual(["src/A/A.csproj", "tests/A.Tests/A.Tests.csproj"]);
    expect(projects[1]?.references).toEqual(["src/A/A.csproj"]);
  });

  it("creates a step per owning project and skips deleted files", async () => {
    const steps = await strykerNetSteps(root, ["src/A/Key.cs", "src/A/Gone.cs", "README.md"]);
    expect(steps.map((s) => s.name)).toEqual(["mutate A"]);
    expect(await strykerNetSteps(root, ["README.md"])).toEqual([]);
  });

  it("reports an engine outcome for changed C# files", async () => {
    const none = await runStrykerNet(root, ["README.md"]);
    expect(none).toEqual({ ok: true, message: "no changed production C# files" });
    const pass: Exec = () => Promise.resolve({ code: 0, output: "" });
    const ok = await runStrykerNet(root, ["src/A/Key.cs"], pass);
    expect(ok.ok).toBe(true);
    expect(ok.message).toContain("1 steps");
    const fail: Exec = async () => {
      await writeReport(["Survived"]);
      return { code: 2, output: "" };
    };
    const bad = await runStrykerNet(root, ["src/A/Key.cs"], fail);
    expect(bad.ok).toBe(false);
    expect(bad.message).toContain("Key.cs:3 Equality Survived");
  });

  it("mutates every project even after one has failed and reports all failures", async () => {
    await mkdir(join(root, "src", "B"), { recursive: true });
    await writeFile(join(root, "src", "B", "B.csproj"), "<Project/>");
    await writeFile(join(root, "src", "B", "Other.cs"), "class Other {}\n");
    const fail: Exec = async () => {
      await writeReport(["Survived"]);
      return { code: 2, output: "" };
    };
    const outcome = await runStrykerNet(root, ["src/A/Key.cs", "src/B/Other.cs"], fail);
    expect(outcome.ok).toBe(false);
    expect(outcome.message).toContain('step "mutate A"');
    expect(outcome.message).toContain("Key.cs:3 Equality Survived");
    expect(outcome.message).toContain('step "mutate B"');
    expect(outcome.message).toContain(
      "src/B/B.csproj: no test project under tests/ references it.",
    );
  });

  it("passes when every mutant is killed", async () => {
    const exec: Exec = async () => {
      await writeReport(["Killed", "Timeout", "Ignored"]);
      return { code: 0, output: "" };
    };
    expect(await mutationStep(job, root, exec).run()).toContain("all mutants killed");
  });

  it("passes when Stryker produced no report", async () => {
    const exec: Exec = () => Promise.resolve({ code: 0, output: "" });
    expect(await mutationStep(job, root, exec).run()).toContain("all mutants killed");
  });

  it("fails and lists survivors even when Stryker exits with 2", async () => {
    const exec: Exec = async () => {
      await writeReport(["Survived", "NoCoverage"]);
      return { code: 2, output: "" };
    };
    await expect(mutationStep(job, root, exec).run()).rejects.toThrow(
      /2 mutant\(s\) not killed[\s\S]*Key.cs:3 Equality Survived/,
    );
  });

  it("fails with the tool output when Stryker breaks without a report", async () => {
    const exec: Exec = () => Promise.resolve({ code: 1, output: "Initial build failed" });
    await expect(mutationStep(job, root, exec).run()).rejects.toThrow("Initial build failed");
  });

  it("fails when no test project references the project", async () => {
    const exec: Exec = () => Promise.resolve({ code: 0, output: "" });
    await expect(mutationStep({ ...job, testProjects: [] }, root, exec).run()).rejects.toThrow(
      "no test project",
    );
  });

  it("fails before running Stryker when a disable comment has no reason", async () => {
    await writeFile(join(root, "src", "A", "Key.cs"), "// Stryker disable once Equality\n");
    let called = false;
    const exec: Exec = () => {
      called = true;
      return Promise.resolve({ code: 0, output: "" });
    };
    await expect(mutationStep(job, root, exec).run()).rejects.toThrow("src/A/Key.cs:1");
    expect(called).toBe(false);
  });
});
