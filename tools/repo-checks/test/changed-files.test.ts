// SPDX-License-Identifier: AGPL-3.0-only
import { execFileSync } from "node:child_process";
import { mkdtemp, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import {
  filterMutableTypeScript,
  gitRunner,
  isMutableTypeScript,
  isFullRun,
  listChangedFiles,
  parseNameList,
  refExists,
  resolveBase,
  type GitRunner,
} from "../src/changed-files.ts";

function fakeGit(options: { originMain: boolean; outputs?: Record<string, string> }): {
  git: GitRunner;
  calls: string[][];
} {
  const calls: string[][] = [];
  const git: GitRunner = (args) => {
    calls.push([...args]);
    if (args[0] === "rev-parse") {
      return options.originMain ? Promise.resolve("") : Promise.reject(new Error("unknown ref"));
    }
    return Promise.resolve(options.outputs?.[args[0] ?? ""] ?? "");
  };
  return { git, calls };
}

describe("parseNameList", () => {
  it("trims lines and drops empty ones", () => {
    expect(parseNameList(" a.ts\n\nb.ts \n")).toEqual(["a.ts", "b.ts"]);
  });
});

describe("refExists", () => {
  it("returns exactly true or false", async () => {
    expect(await refExists(fakeGit({ originMain: true }).git, "x")).toBe(true);
    expect(await refExists(fakeGit({ originMain: false }).git, "x")).toBe(false);
  });
});

describe("resolveBase", () => {
  it("prefers the MUTATE_BASE override", async () => {
    const { git, calls } = fakeGit({ originMain: true });
    expect(await resolveBase(git, { MUTATE_BASE: "release/1.0" })).toBe("release/1.0");
    expect(calls).toEqual([]);
  });

  it("uses the default for an empty override; callers treat that as a full run", async () => {
    const { git } = fakeGit({ originMain: true });
    expect(await resolveBase(git, { MUTATE_BASE: "" })).toBe("origin/main");
  });

  it("falls back to the default when unset", async () => {
    const { git } = fakeGit({ originMain: true });
    expect(await resolveBase(git, { MUTATE_BASE: undefined })).toBe("origin/main");
  });

  it("uses origin/main when it exists", async () => {
    const { git, calls } = fakeGit({ originMain: true });
    expect(await resolveBase(git, {})).toBe("origin/main");
    expect(calls[0]).toEqual(["rev-parse", "--verify", "--quiet", "origin/main^{commit}"]);
  });

  it("falls back to main", async () => {
    const { git } = fakeGit({ originMain: false });
    expect(await resolveBase(git, {})).toBe("main");
  });
});

describe("listChangedFiles", () => {
  it("merges committed, uncommitted and untracked files without duplicates", async () => {
    const { git, calls } = fakeGit({
      originMain: false,
      outputs: { diff: "src/b.ts\nsrc/a.ts\n", "ls-files": "src/new.ts\nsrc/a.ts\n" },
    });
    expect(await listChangedFiles(git, {})).toEqual(["src/a.ts", "src/b.ts", "src/new.ts"]);
    expect(calls).toContainEqual(["diff", "--name-only", "--diff-filter=ACMR", "main...HEAD"]);
    expect(calls).toContainEqual(["diff", "--name-only", "--diff-filter=ACMR", "HEAD"]);
    expect(calls).toContainEqual(["ls-files", "--others", "--exclude-standard"]);
  });
});

describe("isFullRun", () => {
  it("is true only for a present but empty MUTATE_BASE", () => {
    expect(isFullRun({ MUTATE_BASE: "" })).toBe(true);
    expect(isFullRun({})).toBe(false);
    expect(isFullRun({ MUTATE_BASE: undefined })).toBe(false);
    expect(isFullRun({ MUTATE_BASE: "main" })).toBe(false);
  });

  it("lists every tracked and untracked file instead of a diff", async () => {
    const { git, calls } = fakeGit({
      originMain: true,
      outputs: { "ls-files": "src/b.ts\nsrc/a.ts\n", diff: "src/ignored.ts\n" },
    });
    expect(await listChangedFiles(git, { MUTATE_BASE: "" })).toEqual(["src/a.ts", "src/b.ts"]);
    expect(calls).toContainEqual(["ls-files"]);
    expect(calls).toContainEqual(["ls-files", "--others", "--exclude-standard"]);
    expect(calls.some((c) => c[0] === "diff")).toBe(false);
  });
});

describe("isMutableTypeScript", () => {
  it.each([
    "src/runtime/ts/logging/src/logger.ts",
    "tools/repo-checks/src/runner.ts",
    "templates/plugin/src/main.ts",
    "src/x/my-vitest.config.ts",
    "templates/p/my-vitest.shared.ts",
    "templates/p/vitest.other.ts",
  ])("accepts %s", (path) => {
    expect(isMutableTypeScript(path)).toBe(true);
  });

  it.each([
    "src/runtime/ts/logging/test/logger.test.ts",
    "src/x/logger.test.ts",
    "tools/repo-checks/test/fixtures/a.ts",
    "tests/x/a.ts",
    "src/x/types.d.ts",
    "src/runtime/ts/i18n/vitest.config.ts",
    "tools/repo-checks/vitest.config.ts",
    "templates/dataverse-project/vitest.shared.ts",
    "src/x/generated/model.ts",
    "src/x/node_modules/p/a.ts",
    "scripts/check.ts",
    "src/x/readme.md",
    "docs/a.ts",
    "src/a.tsx",
    "mysrc/a.ts",
  ])("rejects %s", (path) => {
    expect(isMutableTypeScript(path)).toBe(false);
  });

  it("filters a list", () => {
    expect(filterMutableTypeScript(["src/a.ts", "docs/a.ts"])).toEqual(["src/a.ts"]);
  });
});

describe("gitRunner", () => {
  it("returns stdout and reports git failures", async () => {
    const dir = await mkdtemp(join(tmpdir(), "git-runner-"));
    try {
      execFileSync("git", ["init", "-q"], { cwd: dir });
      await writeFile(join(dir, "a.txt"), "x");
      const git = gitRunner(dir);
      expect(await git(["ls-files", "--others"])).toBe("a.txt\n");
      await expect(git(["rev-parse", "--verify", "nope"])).rejects.toThrow(
        /^git rev-parse --verify nope: Command failed/,
      );
    } finally {
      await rm(dir, { recursive: true, force: true });
    }
  });
});
