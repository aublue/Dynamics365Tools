// SPDX-License-Identifier: AGPL-3.0-only
import { describe, expect, it } from "vitest";
import type { GitRunner } from "../src/changed-files.ts";
import {
  mutationEngines,
  runMutateChanged,
  strykerJsEngine,
  strykerNetEngine,
  type MutationEngine,
} from "../src/mutation-engines.ts";

const gitWith =
  (changed: string): GitRunner =>
  (args) =>
    args[0] === "rev-parse"
      ? Promise.reject(new Error("no ref"))
      : Promise.resolve(args[0] === "diff" ? changed : "");

function engine(name: string, ok: boolean, seen: string[][] = []): MutationEngine {
  return {
    name,
    run: (_root, changed) => {
      seen.push([...changed]);
      return Promise.resolve({ ok, message: `${name} message` });
    },
  };
}

describe("runMutateChanged", () => {
  it("registers the StrykerJS and Stryker.NET engines", () => {
    expect(mutationEngines).toEqual([strykerJsEngine, strykerNetEngine]);
    expect(strykerJsEngine.name).toBe("StrykerJS");
    expect(strykerNetEngine.name).toBe("Stryker.NET");
  });

  it("succeeds with one line when nothing changed", async () => {
    const lines: string[] = [];
    const seen: string[][] = [];
    const code = await runMutateChanged("/r", {
      engines: [engine("A", true, seen)],
      git: gitWith(""),
      write: (t) => lines.push(t),
    });
    expect(code).toBe(0);
    expect(lines).toEqual(["mutate:changed: no changed files, nothing to mutate."]);
    expect(seen).toEqual([]);
  });

  it("hands engines a normalized repository root without trailing slash", async () => {
    const roots: string[] = [];
    await runMutateChanged("/some/repo/", {
      engines: [
        {
          name: "A",
          run: (root) => {
            roots.push(root);
            return Promise.resolve({ ok: true, message: "" });
          },
        },
      ],
      git: gitWith("src/a.ts\n"),
      write: () => undefined,
    });
    expect(roots).toEqual(["/some/repo"]);
  });

  it("mutates all files when MUTATE_BASE is set but empty", async () => {
    const seen: string[][] = [];
    const git: GitRunner = (args) => Promise.resolve(args[0] === "ls-files" ? "src/a.ts\n" : "");
    const code = await runMutateChanged("/r", {
      engines: [engine("A", true, seen)],
      git,
      env: { MUTATE_BASE: "" },
      write: () => undefined,
    });
    expect(code).toBe(0);
    expect(seen).toEqual([["src/a.ts"]]);
  });

  it("runs every engine with all changed files and fails if any fails", async () => {
    const lines: string[] = [];
    const seen: string[][] = [];
    const code = await runMutateChanged("/r", {
      engines: [engine("A", false, seen), engine("B", true, seen)],
      git: gitWith("src/a.ts\nsrc/Foo.cs\n"),
      env: { MUTATE_BASE: "x" },
      write: (t) => lines.push(t),
    });
    expect(code).toBe(1);
    expect(seen).toEqual([
      ["src/Foo.cs", "src/a.ts"],
      ["src/Foo.cs", "src/a.ts"],
    ]);
    expect(lines[0]).toMatch(/^FAILED A \(\d+\.\d s\): A message$/);
    expect(lines[1]).toMatch(/^OK B \(\d+\.\d s\): B message$/);
  });

  it("reports the elapsed time in seconds", async () => {
    const lines: string[] = [];
    const ticks = [1000, 3500];
    await runMutateChanged("/r", {
      engines: [engine("A", true)],
      git: gitWith("src/a.ts"),
      now: () => ticks.shift() ?? 0,
      write: (t) => lines.push(t),
    });
    expect(lines).toEqual(["OK A (2.5 s): A message"]);
  });

  it("returns 0 when all engines pass", async () => {
    const code = await runMutateChanged("/r", {
      engines: [engine("A", true)],
      git: gitWith("src/a.ts"),
      write: () => undefined,
    });
    expect(code).toBe(0);
  });
});
