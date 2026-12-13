// SPDX-License-Identifier: AGPL-3.0-only
import { mkdir, mkdtemp, readdir, realpath, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import {
  execProcess,
  findUnjustifiedNetDisables,
  loadProjects,
  mutationStep,
  ownerProject,
  parseProjectReferences,
  planMutationJobs,
  runStrykerNet,
  strykerArgs,
  strykerNetSteps,
  type Exec,
  type MutationJob,
  type ProjectInfo,
} from "../src/stryker-net.ts";

describe("ownerProject", () => {
  it("prefers the deepest project regardless of order", () => {
    const nested = "src/a/Nested/N.csproj";
    const outer = "src/a/A.csproj";
    expect(ownerProject("src/a/Nested/X.cs", [nested, outer])).toBe(nested);
    expect(ownerProject("src/a/Nested/X.cs", [outer, nested])).toBe(nested);
    expect(ownerProject("src/a/Other/X.cs", [nested, outer])).toBe(outer);
  });

  it("keeps the first of two projects in the same directory", () => {
    expect(ownerProject("src/a/X.cs", ["src/a/First.csproj", "src/a/Second.csproj"])).toBe(
      "src/a/First.csproj",
    );
  });

  it("ignores projects in sibling directories with a common name prefix", () => {
    expect(ownerProject("src/ab/X.cs", ["src/a/A.csproj"])).toBeUndefined();
  });
});

describe("planMutationJobs", () => {
  const projects: ProjectInfo[] = [
    { path: "src/a/A.csproj", references: [] },
    { path: "src/b/B.csproj", references: ["src/a/A.csproj"] },
    { path: "tests/a/A.Tests.csproj", references: ["src/a/A.csproj"] },
    { path: "tools/x/X.csproj", references: ["src/a/A.csproj"] },
  ];

  it("lists only test projects below tests/ and skips files that are not mutable", () => {
    expect(
      planMutationJobs(
        ["src/a/Key.cs", "src/a/obj/G.cs", "src/a/Generated/G.cs", "README.md", "src/a/x.txt"],
        projects,
      ),
    ).toEqual([
      { project: "src/a/A.csproj", testProjects: ["tests/a/A.Tests.csproj"], files: ["Key.cs"] },
    ]);
  });

  it("makes file paths relative to the project directory and groups them per project", () => {
    const jobs = planMutationJobs(["src/a/Sub/One.cs", "src/b/Two.cs", "src/a/Three.cs"], projects);
    expect(jobs.map((j) => [j.project, j.files])).toEqual([
      ["src/a/A.csproj", ["Sub/One.cs", "Three.cs"]],
      ["src/b/B.csproj", ["Two.cs"]],
    ]);
  });
});

describe("parseProjectReferences", () => {
  it("normalizes Windows separators and relative segments", () => {
    expect(
      parseProjectReferences(
        '<ProjectReference Include="..\\..\\src\\a\\A.csproj" /><ProjectReference Include="../B/B.csproj"/>',
        "tests/x/T.csproj",
      ),
    ).toEqual(["src/a/A.csproj", "tests/B/B.csproj"]);
  });
});

describe("strykerArgs", () => {
  it("builds the exact command line", () => {
    const job: MutationJob = {
      project: "src/runtime/dotnet/A/A.csproj",
      testProjects: ["tests/A.Tests/A.Tests.csproj", "tests/B.Tests/B.Tests.csproj"],
      files: ["Key.cs", "Sub/Other.cs"],
    };
    expect(strykerArgs(job, "/r")).toEqual([
      "dotnet-stryker",
      "-f",
      "/r/stryker-config.json",
      "--project",
      "A.csproj",
      "--test-project",
      "/r/tests/A.Tests/A.Tests.csproj",
      "--test-project",
      "/r/tests/B.Tests/B.Tests.csproj",
      "--target-framework",
      "net11.0",
      "-O",
      "/r/reports/mutation/net/A",
      "--mutate",
      "**/Key.cs",
      "--mutate",
      "**/Sub/Other.cs",
      "--mutate",
      "!**/*.g.cs",
      "--mutate",
      "!**/Generated/**",
      "--mutate",
      "!**/obj/**",
      "--mutate",
      "!**/bin/**",
    ]);
  });
});

describe("findUnjustifiedNetDisables", () => {
  it("accepts reasons and flags every unjustified line", () => {
    expect(
      findUnjustifiedNetDisables(
        "A.cs",
        "ok\n// Stryker disable once Equality: reason\n//Stryker disable all\nx // Stryker disable once Linq:\n",
      ),
    ).toEqual([
      'A.cs:3: "Stryker disable" needs a reason after a colon',
      'A.cs:4: "Stryker disable" needs a reason after a colon',
    ]);
    expect(findUnjustifiedNetDisables("A.cs", "// Stryker restore all\n")).toEqual([]);
  });
});

describe("execProcess", () => {
  it("captures stdout and stderr, runs in cwd and closes stdin", async () => {
    const dir = await mkdtemp(join(tmpdir(), "exec-"));
    try {
      const script =
        "console.log('out');console.error('err');console.log(process.cwd());console.log(require('fs').fstatSync(0).isCharacterDevice())";
      const result = await execProcess("node", ["-e", script], dir);
      expect(result.code).toBe(0);
      expect(result.output.split("\n")).toEqual(
        expect.arrayContaining(["out", "err", await realpath(dir), "true"]),
      );
    } finally {
      await rm(dir, { recursive: true, force: true });
    }
  });
});

describe("with a repository on disk", () => {
  let base = "";
  let root = "";
  beforeEach(async () => {
    base = await mkdtemp(join(tmpdir(), "net-details-"));
    // The repository path itself contains build-output style directory names.
    root = join(base, "bin", "obj", "repo");
    await mkdir(join(root, "src", "A"), { recursive: true });
    await mkdir(join(root, "tests", "A.Tests"), { recursive: true });
    await writeFile(join(root, "src", "A", "A.csproj"), "<Project/>");
    await writeFile(join(root, "src", "A", "Key.cs"), "class Key {}\n");
    await writeFile(
      join(root, "tests", "A.Tests", "A.Tests.csproj"),
      '<Project><ItemGroup><ProjectReference Include="..\\..\\src\\A\\A.csproj" /></ItemGroup></Project>',
    );
  });
  afterEach(async () => {
    await rm(base, { recursive: true, force: true });
  });

  const job: MutationJob = {
    project: "src/A/A.csproj",
    testProjects: ["tests/A.Tests/A.Tests.csproj"],
    files: ["Key.cs"],
  };

  it("finds projects although the repository path contains bin and obj", async () => {
    expect((await loadProjects(root)).map((p) => p.path)).toEqual([
      "src/A/A.csproj",
      "tests/A.Tests/A.Tests.csproj",
    ]);
  });

  it("only mutates files that still exist", async () => {
    const calls: [string, readonly string[], string][] = [];
    const exec: Exec = (command, args, cwd) => {
      calls.push([command, args, cwd]);
      return Promise.resolve({ code: 0, output: "" });
    };
    const steps = await strykerNetSteps(root, ["src/A/Key.cs", "src/A/Gone.cs", "README.md"], exec);
    expect(steps).toHaveLength(1);
    await steps[0]?.run();
    expect(calls).toHaveLength(1);
    const [command, args, cwd] = calls[0] ?? ["", [], ""];
    expect(command).toBe("dotnet");
    expect(cwd).toBe(join(root, "tests", "A.Tests"));
    expect(args.filter((a) => a.startsWith("**/"))).toEqual(["**/Key.cs"]);
    expect(await strykerNetSteps(root, ["src/A/Gone.cs"], exec)).toEqual([]);
  });

  it("removes stale output before running and reports survivors line by line", async () => {
    const output = join(root, "reports", "mutation", "net", "A");
    await mkdir(join(output, "old", "deep"), { recursive: true });
    await writeFile(join(output, "old", "deep", "stale.txt"), "x");
    let seenAtRun: string[] = [];
    const exec: Exec = async () => {
      seenAtRun = await readdir(output).catch(() => []);
      const dir = join(output, "reports");
      await mkdir(dir, { recursive: true });
      const mutant = (line: number, mutatorName: string): object => ({
        status: "Survived",
        mutatorName,
        location: { start: { line } },
      });
      await writeFile(
        join(dir, "mutation-report.json"),
        JSON.stringify({ files: { "Key.cs": { mutants: [mutant(1, "One"), mutant(2, "Two")] } } }),
      );
      return { code: 2, output: "" };
    };
    await expect(mutationStep(job, root, exec).run()).rejects.toThrow(
      new Error(
        "src/A/A.csproj: 2 mutant(s) not killed:\n  Key.cs:1 One Survived\n  Key.cs:2 Two Survived",
      ),
    );
    expect(seenAtRun).toEqual([]);
  });

  it("lists every unjustified disable comment on its own line", async () => {
    await writeFile(
      join(root, "src", "A", "Key.cs"),
      "// Stryker disable once X\nclass Key {}\n// Stryker disable once Y\n",
    );
    const exec: Exec = () => Promise.resolve({ code: 0, output: "" });
    await expect(mutationStep(job, root, exec).run()).rejects.toThrow(
      new Error(
        'src/A/Key.cs:1: "Stryker disable" needs a reason after a colon\nsrc/A/Key.cs:3: "Stryker disable" needs a reason after a colon',
      ),
    );
  });

  it("labels the engine messages", async () => {
    const pass: Exec = () => Promise.resolve({ code: 0, output: "" });
    expect((await runStrykerNet(root, ["src/A/Key.cs"], pass)).message).toMatch(
      /^OK mutate:net: 1 steps in /,
    );
    const fail: Exec = () => Promise.resolve({ code: 1, output: "boom" });
    expect((await runStrykerNet(root, ["src/A/Key.cs"], fail)).message).toMatch(
      /^FAILED mutate:net: step "mutate A"\n/,
    );
  });
});
