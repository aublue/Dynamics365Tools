// SPDX-License-Identifier: AGPL-3.0-only
import { mkdtemp, mkdir, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { main } from "../src/cli.ts";
import { buildPipeline, findTestProjects } from "../src/pipelines.ts";
import {
  commandStep,
  exitCode,
  formatJson,
  formatText,
  runSteps,
  type Step,
} from "../src/runner.ts";

const ok = (name: string, output = ""): Step => ({ name, run: () => Promise.resolve(output) });
const fail = (name: string, message: string): Step => ({
  name,
  run: () => Promise.reject(new Error(message)),
});

function throwString(): never {
  // eslint-disable-next-line @typescript-eslint/only-throw-error
  throw "plain";
}

describe("runSteps", () => {
  it("runs steps in order and stops at the first failure", async () => {
    const result = await runSteps([ok("a"), fail("b", "boom"), ok("c")]);
    expect(result.steps.map((s) => [s.name, s.ok])).toEqual([
      ["a", true],
      ["b", false],
    ]);
    expect(exitCode(result)).toBe(1);
  });

  it("runs every step and still fails when asked to continue after a failure", async () => {
    const result = await runSteps([fail("a", "first"), ok("b"), fail("c", "second")], {
      continueOnFailure: true,
    });
    expect(result.steps.map((s) => [s.name, s.ok])).toEqual([
      ["a", false],
      ["b", true],
      ["c", false],
    ]);
    expect(exitCode(result)).toBe(1);
    expect(formatText(result, "mutate:net")).toBe(
      'FAILED mutate:net: step "a"\nfirst\nFAILED mutate:net: step "c"\nsecond',
    );
  });

  it("stops at the first failure when continuing is explicitly off", async () => {
    const result = await runSteps([fail("a", "x"), ok("b")], { continueOnFailure: false });
    expect(result.steps.map((s) => s.name)).toEqual(["a"]);
  });

  it("stringifies non-Error rejections", async () => {
    const step: Step = { name: "x", run: () => Promise.resolve().then(throwString) };
    const result = await runSteps([step]);
    expect(result.steps[0]?.output).toBe("plain");
  });
});

describe("formatting", () => {
  it("is a single summary line on success", async () => {
    const result = await runSteps([ok("a", "noisy output"), ok("b")]);
    const text = formatText(result, "check:fast");
    expect(text).toMatch(/^OK check:fast: 2 steps in \d+\.\d s$/);
    expect(exitCode(result)).toBe(0);
  });

  it("shows only the failing step output on failure", async () => {
    const result = await runSteps([ok("a", "noisy output"), fail("b", "the error\n")]);
    expect(formatText(result, "check:fast")).toBe('FAILED check:fast: step "b"\nthe error');
  });

  it("emits JSON with output only for failed steps", async () => {
    const result = await runSteps([ok("a", "noisy"), fail("b", "bad")]);
    const parsed = JSON.parse(formatJson(result)) as { steps: Record<string, unknown>[] };
    expect(parsed.steps[0]).not.toHaveProperty("output");
    expect(parsed.steps[1]).toMatchObject({ name: "b", ok: false, output: "bad" });
    expect(parsed.steps[1]).toHaveProperty("durationMs");
  });

  it("sums the step durations in seconds", () => {
    const steps = [
      { name: "a", ok: true, durationMs: 1500 },
      { name: "b", ok: true, durationMs: 1000 },
    ];
    expect(formatText({ steps }, "pack")).toBe("OK pack: 2 steps in 2.5 s");
    expect(JSON.parse(formatJson({ steps }))).toEqual({ steps });
  });

  it("measures each step in milliseconds", async () => {
    const result = await runSteps([ok("a"), fail("b", "x")]);
    for (const step of result.steps) {
      expect(step.durationMs).toBeGreaterThanOrEqual(0);
      expect(step.durationMs).toBeLessThan(60_000);
    }
  });

  it("handles a failed step without output", () => {
    expect(formatText({ steps: [{ name: "n", ok: false, durationMs: 1 }] }, "l")).toBe(
      'FAILED l: step "n"',
    );
  });
});

describe("commandStep", () => {
  it("captures stdout and stderr on success", async () => {
    const step = commandStep("t", process.execPath, [
      "-e",
      "console.log('out');console.error('err')",
    ]);
    const output = await step.run();
    expect(output).toContain("out");
    expect(output).toContain("err");
  });

  it("rejects with the output on a non-zero exit", async () => {
    const step = commandStep("t", process.execPath, ["-e", "console.log('bad');process.exit(3)"]);
    await expect(step.run()).rejects.toThrow("bad");
  });

  it("rejects with the exit code when there is no output", async () => {
    const step = commandStep("t", process.execPath, ["-e", "process.exit(4)"]);
    await expect(step.run()).rejects.toThrow("exited with code 4");
  });

  it("runs in the given folder with the given environment", async () => {
    const folder = await mkdtemp(join(tmpdir(), "runner-cwd-"));
    try {
      const step = commandStep(
        "t",
        process.execPath,
        ["-e", "console.log(process.cwd() + '|' + process.env.RUNNER_TEST)"],
        { cwd: folder, env: { ...process.env, RUNNER_TEST: "set" } },
      );
      expect((await step.run()).trim()).toBe(`${folder}|set`);
    } finally {
      await rm(folder, { recursive: true, force: true });
    }
  });

  it("gives the child no standard input", async () => {
    const step = commandStep("t", process.execPath, [
      "-e",
      "process.stdin.on('data', () => {}); process.stdin.on('end', () => console.log('eof'))",
    ]);
    expect((await step.run()).trim()).toBe("eof");
  }, 10_000);

  it("rejects when the command cannot be started", async () => {
    await expect(commandStep("t", "definitely-not-a-command-xyz", []).run()).rejects.toThrow(
      "definitely-not-a-command-xyz: spawn definitely-not-a-command-xyz ENOENT",
    );
  });
});

describe("main", () => {
  const collect = (): { lines: string[]; io: { write: (t: string) => void } } => {
    const lines: string[] = [];
    return { lines, io: { write: (t) => lines.push(t) } };
  };

  it("prints usage and returns 2 for unknown commands", async () => {
    const { lines, io } = collect();
    expect(await main(["nope"], ".", io)).toBe(2);
    expect(lines[0]).toContain("Usage");
  });

  it("returns 0 and a summary line on success", async () => {
    const { lines, io } = collect();
    expect(await main(["fast"], ".", io, () => Promise.resolve([ok("a")]))).toBe(0);
    expect(lines).toHaveLength(1);
    expect(lines[0]).toMatch(/^OK check:fast/);
  });

  it("accepts options before the command", async () => {
    const { lines, io } = collect();
    expect(await main(["--json", "fast"], ".", io, () => Promise.resolve([ok("a")]))).toBe(0);
    expect(JSON.parse(lines[0] ?? "")).toEqual({
      steps: [{ name: "a", ok: true, durationMs: expect.any(Number) as number }],
    });
  });

  it("returns 1 and JSON on failure with --json", async () => {
    const { lines, io } = collect();
    const code = await main(["full", "--json"], ".", io, () => Promise.resolve([fail("a", "x")]));
    expect(code).toBe(1);
    expect(JSON.parse(lines[0] ?? "")).toEqual({
      steps: [{ name: "a", ok: false, durationMs: expect.any(Number) as number, output: "x" }],
    });
  });
});

describe("pipelines", () => {
  it("fast has no coverage gate, full adds coverage and mutation", async () => {
    const root = await mkdtemp(join(tmpdir(), "repo-checks-"));
    try {
      await mkdir(join(root, "tests", "A.Tests"), { recursive: true });
      await writeFile(join(root, "tests", "A.Tests", "A.Tests.csproj"), "<Project/>");
      await writeFile(join(root, "tests", "A.Tests", "readme.md"), "x");
      const fast = (await buildPipeline("fast", root)).map((s) => s.name);
      const full = (await buildPipeline("full", root)).map((s) => s.name);
      expect(fast).toEqual([
        "format:check",
        "lint",
        "typecheck",
        "ts tests",
        "dotnet build",
        "gen:check",
        "dotnet test",
        "license check",
        "spdx check",
        "ts boundary check",
        "client api coverage",
      ]);
      expect(full).toEqual([
        "format:check",
        "lint",
        "typecheck",
        "ts tests + coverage",
        "dotnet build",
        "gen:check",
        "license check",
        "spdx check",
        "ts boundary check",
        "client api coverage",
        "coverage cleanup",
        "dotnet coverage A.Tests",
        "dotnet coverage gate",
        "mutate:changed",
      ]);
      expect((await findTestProjects(root)).map((p) => p.name)).toEqual(["A.Tests"]);
    } finally {
      await rm(root, { recursive: true, force: true });
    }
  });

  it("cleanup step recreates the results directory and the gate fails without reports", async () => {
    const root = await mkdtemp(join(tmpdir(), "repo-checks-"));
    try {
      await mkdir(join(root, "tests", "A.Tests"), { recursive: true });
      await writeFile(join(root, "tests", "A.Tests", "A.Tests.csproj"), "<Project/>");
      const steps = await buildPipeline("full", root);
      const cleanup = steps.find((s) => s.name === "coverage cleanup");
      const gate = steps.find((s) => s.name === "dotnet coverage gate");
      await expect(cleanup?.run()).resolves.toBe("");
      await expect(gate?.run()).rejects.toThrow("no coverage.cobertura.xml");
    } finally {
      await rm(root, { recursive: true, force: true });
    }
  });
});
