// SPDX-License-Identifier: AGPL-3.0-only
import { mkdir, mkdtemp, readFile, realpath, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { describe, expect, it } from "vitest";
import {
  buildStrykerArgs,
  defaultStrykerJsDeps,
  JS_REPORT_PATH,
  execCapture,
  findFailures,
  findUnjustifiedDisables,
  formatFailures,
  parseReport,
  runStrykerJs,
  scanDisableComments,
  type CommandExec,
  type StrykerJsDeps,
} from "../src/stryker-js.ts";

const fixture = (name: string): Promise<string> =>
  readFile(new URL(`./fixtures/${name}`, import.meta.url), "utf8");

describe("buildStrykerArgs", () => {
  it("passes the files as one comma separated --mutate value", () => {
    expect(buildStrykerArgs(["src/a.ts", "tools/b.ts"])).toEqual([
      "stryker",
      "run",
      "--mutate",
      "src/a.ts,tools/b.ts",
    ]);
  });
});

describe("report evaluation", () => {
  it("treats only Survived and NoCoverage as failures", async () => {
    const failures = findFailures(parseReport(await fixture("mutation-report.json")));
    expect(failures).toEqual([
      { file: "src/a.ts", line: 7, mutator: "ConditionalExpression", status: "Survived" },
      { file: "src/a.ts", line: 9, mutator: "BlockStatement", status: "NoCoverage" },
    ]);
  });

  it("formats failures one per line", () => {
    expect(
      formatFailures([{ file: "src/a.ts", line: 7, mutator: "StringLiteral", status: "Survived" }]),
    ).toBe("1 mutant(s) not killed:\n  src/a.ts:7 Survived StringLiteral");
  });

  it.each(["null", "[]", '{"x":1}', "7"])("rejects a report without files: %s", (json) => {
    expect(() => parseReport(json)).toThrow("no 'files' section");
  });
});

describe("findUnjustifiedDisables", () => {
  it("accepts disables with mutators and a reason", () => {
    const source = [
      "// Stryker disable next-line EqualityOperator: loop bound is not observable",
      "// Stryker disable StringLiteral,ArrayDeclaration : reason",
      "const x = 1; // Stryker disable next-line all: generated",
    ].join("\n");
    expect(findUnjustifiedDisables(source)).toEqual([]);
  });

  it.each([
    "// Stryker disable next-line all",
    "// Stryker disable next-line all:",
    "// Stryker disable next-line all:   ",
    "// Stryker disable all",
    "// Stryker disable",
    "// Stryker disable: because",
    "// Stryker disable next-line: because",
    "// Stryker disable next-line",
  ])("reports %j", (line) => {
    expect(findUnjustifiedDisables(`ok\n${line}`)).toEqual([2]);
  });

  it("ignores restore comments and unrelated text", () => {
    expect(findUnjustifiedDisables("// Stryker restore all\n// disable things")).toEqual([]);
  });

  it("scans several files", async () => {
    const files: Record<string, string> = { "a.ts": "// Stryker disable all", "b.ts": "x" };
    const messages = await scanDisableComments(["a.ts", "b.ts"], (p) =>
      Promise.resolve(files[p] ?? ""),
    );
    expect(messages).toHaveLength(1);
    expect(messages[0]).toContain("a.ts:1");
  });
});

describe("execCapture", () => {
  it("captures output and exit code", async () => {
    const result = await execCapture(
      process.execPath,
      ["-e", "console.log('out');console.error('err');process.exit(3)"],
      process.cwd(),
    );
    expect(result.code).toBe(3);
    expect(result.output).toContain("out");
    expect(result.output).toContain("err");
  });

  it("runs in the given working directory", async () => {
    const dir = await realpath(tmpdir());
    const result = await execCapture(process.execPath, ["-p", "process.cwd()"], dir);
    expect(result.output.trim()).toBe(dir);
  });

  it("reports a missing command with code 127", async () => {
    const result = await execCapture("definitely-not-a-command", [], process.cwd());
    expect(result.code).toBe(127);
    expect(result.output).not.toBe("");
  });
});

describe("defaultStrykerJsDeps", () => {
  it("reads files as text", async () => {
    const path = new URL("./fixtures/mutation-report.json", import.meta.url);
    expect(await defaultStrykerJsDeps.read(path.pathname)).toContain('"schemaVersion"');
  });
});

describe("runStrykerJs", () => {
  async function withRoot<T>(action: (root: string) => Promise<T>): Promise<T> {
    const root = await mkdtemp(join(tmpdir(), "stryker-js-"));
    try {
      return await action(root);
    } finally {
      await rm(root, { recursive: true, force: true });
    }
  }

  function deps(report: string | undefined, sources: Record<string, string> = {}) {
    const calls: { command: string; args: readonly string[]; cwd: string }[] = [];
    const exec: CommandExec = (command, args, cwd) => {
      calls.push({ command, args, cwd });
      return Promise.resolve({ code: 1, output: "stryker output" });
    };
    const read = (path: string): Promise<string> => {
      if (path.endsWith("mutation.json")) {
        return report === undefined ? Promise.reject(new Error("ENOENT")) : Promise.resolve(report);
      }
      return Promise.resolve(sources[path.slice(path.lastIndexOf("/") + 1)] ?? "");
    };
    const value: StrykerJsDeps = { exec, read };
    return { value, calls };
  }

  it("succeeds without running Stryker when no TypeScript file is relevant", async () => {
    const { value, calls } = deps(undefined);
    const outcome = await runStrykerJs("/r", ["docs/a.md", "src/x/a.test.ts"], value);
    expect(outcome).toEqual({ ok: true, message: "no changed TypeScript files" });
    expect(calls).toEqual([]);
  });

  it("fails on an unjustified disable comment before running Stryker", async () => {
    await withRoot(async (root) => {
      const { value, calls } = deps(undefined, { "a.ts": "// Stryker disable all" });
      const outcome = await runStrykerJs(root, ["src/a.ts"], value);
      expect(outcome.ok).toBe(false);
      expect(outcome.message).toMatch(
        /^Unjustified Stryker disable comments:\n {2}.*src\/a\.ts:1 needs mutators and a reason/,
      );
      expect(calls).toEqual([]);
    });
  });

  it("fails and lists survivors and uncovered mutants", async () => {
    await withRoot(async (root) => {
      const { value, calls } = deps(await fixture("mutation-report.json"));
      const outcome = await runStrykerJs(root, ["src/a.ts", "src/b.ts"], value);
      expect(outcome.ok).toBe(false);
      expect(outcome.message).toContain("src/a.ts:7 Survived ConditionalExpression");
      expect(outcome.message).toContain("src/a.ts:9 NoCoverage BlockStatement");
      expect(calls).toEqual([
        {
          command: "npx",
          args: ["--no-install", "stryker", "run", "--mutate", "src/a.ts,src/b.ts"],
          cwd: root,
        },
      ]);
    });
  });

  it("passes when every mutant is killed, timed out or ignored", async () => {
    await withRoot(async (root) => {
      const report = JSON.stringify({
        files: {
          "src/a.ts": {
            mutants: [
              { mutatorName: "X", status: "Killed", location: { start: { line: 1 } } },
              { mutatorName: "X", status: "Timeout", location: { start: { line: 2 } } },
              { mutatorName: "X", status: "Ignored", location: { start: { line: 3 } } },
            ],
          },
        },
      });
      const { value } = deps(report);
      expect(await runStrykerJs(root, ["src/a.ts"], value)).toEqual({
        ok: true,
        message: "1 file(s) tested, no surviving mutants",
      });
    });
  });

  it("removes a stale report from an earlier run", async () => {
    await withRoot(async (root) => {
      const reportPath = join(root, JS_REPORT_PATH);
      await mkdir(dirname(reportPath), { recursive: true });
      await writeFile(reportPath, '{"files":{}}');
      const exec: CommandExec = () => Promise.resolve({ code: 1, output: "crashed" });
      const outcome = await runStrykerJs(root, ["src/a.ts"], {
        exec,
        read: (path) => (path.endsWith(".json") ? readFile(path, "utf8") : Promise.resolve("")),
      });
      expect(outcome.ok).toBe(false);
      expect(outcome.message).toContain("crashed");
    });
  });

  it.each([undefined, "not json"])(
    "fails with Stryker output when the report is %j",
    async (report) => {
      await withRoot(async (root) => {
        const { value } = deps(report);
        const outcome = await runStrykerJs(root, ["src/a.ts"], value);
        expect(outcome.ok).toBe(false);
        expect(outcome.message).toContain("exit 1");
        expect(outcome.message).toContain("stryker output");
      });
    },
  );
});
