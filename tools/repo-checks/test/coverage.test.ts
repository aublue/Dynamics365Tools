// SPDX-License-Identifier: AGPL-3.0-only
import { cp, mkdtemp, mkdir, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { parseCobertura, percentage } from "../src/cobertura.ts";
import { assertDotnetCoverage, checkThresholds } from "../src/coverage-gate.ts";
import { readFileSync } from "node:fs";

const fixture = (name: string): string =>
  readFileSync(new URL(`./fixtures/${name}`, import.meta.url), "utf8");

describe("parseCobertura", () => {
  it("reads line and branch totals", () => {
    expect(parseCobertura(fixture("good.cobertura.xml"))).toEqual({
      linesValid: 100,
      linesCovered: 95,
      branchesValid: 10,
      branchesCovered: 9,
    });
  });

  it("rejects documents without a coverage element", () => {
    expect(() => parseCobertura("<foo/>")).toThrow("<coverage> element not found");
  });

  it("rejects reports with missing counters", () => {
    expect(() => parseCobertura('<coverage lines-valid="1">')).toThrow("lines-covered");
  });
});

describe("percentage", () => {
  it("computes the ratio and treats empty metrics as covered", () => {
    expect(percentage(1, 4)).toBe(25);
    expect(percentage(0, 0)).toBe(100);
  });
});

describe("checkThresholds", () => {
  it("passes at exactly the minimum", () => {
    const summary = { linesValid: 10, linesCovered: 9, branchesValid: 10, branchesCovered: 9 };
    expect(checkThresholds([{ project: "A", summary }], 90)).toEqual([]);
  });

  it("reports line and branch violations per project", () => {
    const summary = { linesValid: 10, linesCovered: 8, branchesValid: 10, branchesCovered: 5 };
    expect(checkThresholds([{ project: "A", summary }], 90)).toEqual([
      "A: line coverage 80.0 % is below 90 %",
      "A: branch coverage 50.0 % is below 90 %",
    ]);
  });
});

describe("assertDotnetCoverage", () => {
  let root: string;

  beforeEach(async () => {
    root = await mkdtemp(join(tmpdir(), "repo-checks-"));
  });

  afterEach(async () => {
    await rm(root, { recursive: true, force: true });
  });

  async function mkdirIn(...parts: string[]): Promise<string> {
    const dir = join(...parts);
    await mkdir(dir, { recursive: true });
    return dir;
  }

  async function place(project: string, name: string): Promise<void> {
    const dir = join(root, project, "guid");
    await mkdir(dir, { recursive: true });
    await cp(new URL(`./fixtures/${name}`, import.meta.url), join(dir, "coverage.cobertura.xml"));
  }

  it("summarizes passing projects", async () => {
    await place("A", "good.cobertura.xml");
    await place("B", "no-branches.cobertura.xml");
    await expect(assertDotnetCoverage(root, ["A"], 90)).resolves.toContain("1 .NET test project");
  });

  it("fails with the violations of a project below the minimum", async () => {
    await place("A", "low-branch.cobertura.xml");
    await expect(assertDotnetCoverage(root, ["A"], 90)).rejects.toThrow(
      "A: branch coverage 50.0 %",
    );
  });

  it("lists every violation on its own line", async () => {
    const dir = join(root, "A", "guid");
    await mkdir(dir, { recursive: true });
    await writeFile(
      join(dir, "coverage.cobertura.xml"),
      '<coverage lines-covered="1" lines-valid="2" branches-covered="1" branches-valid="4">',
    );
    await expect(assertDotnetCoverage(root, ["A"], 90)).rejects.toThrow(
      "A: line coverage 50.0 % is below 90 %\nA: branch coverage 25.0 % is below 90 %",
    );
  });

  it("reads the report file, not other files or a folder of the same name", async () => {
    await writeFile(join(await mkdirIn(root, "A"), "readme.txt"), "not a report");
    const folder = await mkdirIn(root, "A", "coverage.cobertura.xml");
    await cp(
      new URL("./fixtures/low-branch.cobertura.xml", import.meta.url),
      join(folder, "coverage.cobertura.xml"),
    );
    await expect(assertDotnetCoverage(root, ["A"], 90)).rejects.toThrow(
      "A: branch coverage 50.0 %",
    );
  });

  it("fails when no report exists", async () => {
    await expect(assertDotnetCoverage(root, ["Missing"], 90)).rejects.toThrow(
      "no coverage.cobertura.xml",
    );
  });
});
