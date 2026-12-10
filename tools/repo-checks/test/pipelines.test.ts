// SPDX-License-Identifier: AGPL-3.0-only
import { cp, mkdir, mkdtemp, readdir, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Step } from "../src/runner.ts";

const recorded = vi.hoisted(() => new Map<string, string[]>());

vi.mock("../src/runner.ts", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../src/runner.ts")>()),
  // Records the command line instead of spawning a process.
  commandStep: (name: string, command: string, args: readonly string[]): Step => {
    recorded.set(name, [command, ...args]);
    return { name, run: () => Promise.resolve("") };
  },
}));

const { buildPipeline, findTestProjects } = await import("../src/pipelines.ts");

let root = "";
beforeEach(async () => {
  recorded.clear();
  root = await mkdtemp(join(tmpdir(), "pipelines-"));
  for (const name of ["C.Tests", "A.Tests", "D.Tests", "B.Tests"]) {
    await mkdir(join(root, "tests", name), { recursive: true });
    await writeFile(join(root, "tests", name, `${name}.csproj`), "<Project/>");
  }
});
afterEach(async () => {
  await rm(root, { recursive: true, force: true });
});

describe("fast pipeline commands", () => {
  it("runs the quality tools through the task scripts and dotnet", async () => {
    await buildPipeline("fast", root);
    expect(recorded.get("format:check")).toEqual(["npm", "run", "--silent", "format:check"]);
    expect(recorded.get("lint")).toEqual(["npm", "run", "--silent", "lint"]);
    expect(recorded.get("typecheck")).toEqual(["npm", "run", "--silent", "typecheck"]);
    expect(recorded.get("ts tests")).toEqual(["npx", "vitest", "run"]);
    expect(recorded.get("gen:check")).toEqual(["npm", "run", "--silent", "gen:check"]);
    expect(recorded.get("dotnet build")).toEqual([
      "dotnet",
      "build",
      "Dynamics365Tools.slnx",
      "--nologo",
      "-v",
      "q",
    ]);
    expect(recorded.get("dotnet test")).toEqual([
      "dotnet",
      "test",
      "Dynamics365Tools.slnx",
      "--no-build",
      "--nologo",
      "-v",
      "q",
    ]);
  });
});

describe("full pipeline commands", () => {
  it("uses coverage and mutation scripts and collects coverage per test project", async () => {
    const names = (await buildPipeline("full", root)).map((s) => s.name);
    expect(names).not.toContain("ts tests");
    expect(names).not.toContain("dotnet test");
    expect(recorded.get("ts tests + coverage")).toEqual(["npm", "run", "--silent", "test"]);
    expect(recorded.get("mutate:changed")).toEqual(["npm", "run", "--silent", "mutate:changed"]);
    const resultsRoot = join(root, "tests", "TestResults", "repo-checks");
    for (const name of ["A.Tests", "B.Tests", "C.Tests", "D.Tests"]) {
      expect(recorded.get(`dotnet coverage ${name}`)).toEqual([
        "dotnet",
        "test",
        join(root, "tests", name, `${name}.csproj`),
        "--no-build",
        "--nologo",
        "-v",
        "q",
        "--collect:XPlat Code Coverage",
        "--results-directory",
        join(resultsRoot, name),
      ]);
    }
  });

  it("orders test projects by name, not by directory", async () => {
    await mkdir(join(root, "tests", "AAA"), { recursive: true });
    await writeFile(join(root, "tests", "AAA", "Z.Tests.csproj"), "<Project/>");
    await mkdir(join(root, "tests", "ZZZ"), { recursive: true });
    await writeFile(join(root, "tests", "ZZZ", "0.Tests.csproj"), "<Project/>");
    expect((await findTestProjects(root)).map((p) => p.name)).toEqual([
      "0.Tests",
      "A.Tests",
      "B.Tests",
      "C.Tests",
      "D.Tests",
      "Z.Tests",
    ]);
  });

  it("returns the project path and name", async () => {
    const projects = await findTestProjects(root);
    expect(projects.map((p) => p.name)).toEqual(["A.Tests", "B.Tests", "C.Tests", "D.Tests"]);
    expect(projects[0]?.path).toBe(join(root, "tests", "A.Tests", "A.Tests.csproj"));
  });

  it("ignores projects below tests/ that are not test projects, such as sample plug-ins", async () => {
    await mkdir(join(root, "tests", "fixtures", "Sample"), { recursive: true });
    await writeFile(
      join(root, "tests", "fixtures", "Sample", "Sample.Plugins.csproj"),
      "<Project/>",
    );
    await writeFile(join(root, "tests", "fixtures", "Sample", "Tests.csproj"), "<Project/>");
    expect((await findTestProjects(root)).map((p) => p.name)).toEqual([
      "A.Tests",
      "B.Tests",
      "C.Tests",
      "D.Tests",
    ]);
  });

  it("finds the test projects of the project template and skips build output", async () => {
    await mkdir(join(root, "templates", "p", "backend", "T.Tests"), { recursive: true });
    await writeFile(
      join(root, "templates", "p", "backend", "T.Tests", "T.Tests.csproj"),
      "<Project/>",
    );
    await mkdir(join(root, "templates", "p", "backend", "node_modules", "X"), { recursive: true });
    await writeFile(
      join(root, "templates", "p", "backend", "node_modules", "X", "X.Tests.csproj"),
      "<Project/>",
    );
    expect((await findTestProjects(root)).map((p) => p.name)).toEqual([
      "A.Tests",
      "B.Tests",
      "C.Tests",
      "D.Tests",
      "T.Tests",
    ]);
  });

  it("ignores directories and other file types when finding test projects", async () => {
    await mkdir(join(root, "tests", "Odd.csproj"), { recursive: true });
    await writeFile(join(root, "tests", "A.Tests", "A.Tests.csproj.bak"), "x");
    await mkdir(join(root, "src", "Other"), { recursive: true });
    await writeFile(join(root, "src", "Other", "Other.csproj"), "<Project/>");
    await writeFile(join(root, "src", "Other", "Outside.Tests.csproj"), "<Project/>");
    expect((await findTestProjects(root)).map((p) => p.name)).toEqual([
      "A.Tests",
      "B.Tests",
      "C.Tests",
      "D.Tests",
    ]);
  });
});

describe("coverage steps", () => {
  const results = (): string => join(root, "tests", "TestResults", "repo-checks");

  async function step(name: string): Promise<Step> {
    const found = (await buildPipeline("full", root)).find((s) => s.name === name);
    if (found === undefined) {
      throw new Error(name);
    }
    return found;
  }

  it("cleanup removes stale results and recreates the directory", async () => {
    await mkdir(join(results(), "old"), { recursive: true });
    await writeFile(join(results(), "old", "stale.txt"), "x");
    expect(await (await step("coverage cleanup")).run()).toBe("");
    expect(await readdir(results())).toEqual([]);
  });

  async function seed(project: string, fixture: string): Promise<void> {
    await mkdir(join(results(), project, "guid"), { recursive: true });
    await cp(
      new URL(`./fixtures/${fixture}`, import.meta.url),
      join(results(), project, "guid", "coverage.cobertura.xml"),
    );
  }

  it("the gate accepts reports at the 90 % minimum and counts all projects", async () => {
    for (const name of ["A.Tests", "B.Tests", "C.Tests", "D.Tests"]) {
      await seed(name, "good.cobertura.xml");
    }
    expect(await (await step("dotnet coverage gate")).run()).toBe(
      "4 .NET test project(s) at or above 90 % line and branch coverage",
    );
  });

  it("the gate rejects a report below the minimum", async () => {
    for (const name of ["A.Tests", "C.Tests", "D.Tests"]) {
      await seed(name, "good.cobertura.xml");
    }
    await seed("B.Tests", "low-branch.cobertura.xml");
    await expect((await step("dotnet coverage gate")).run()).rejects.toThrow(/B\.Tests.*branch/);
  });
});
