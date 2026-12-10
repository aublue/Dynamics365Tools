// SPDX-License-Identifier: AGPL-3.0-only
import { mkdtemp, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import {
  checkDependency,
  explainExpression,
  findException,
  loadMatrix,
  parseMatrix,
  type Dependency,
} from "../src/license-matrix.ts";

const F = "license-matrix.yml";

describe("buildTooling", () => {
  it("defaults to an empty list and reads the configured workspaces", () => {
    expect(parseMatrix("licenses: {}").buildTooling).toEqual([]);
    expect(parseMatrix("licenses: {}\nbuildTooling: [a, b]").buildTooling).toEqual(["a", "b"]);
    expect(() => parseMatrix("licenses: {}\nbuildTooling: 1")).toThrow(/buildTooling/);
  });
});

describe("parseMatrix errors", () => {
  const OK_LICENSE = "licenses:\n  MIT: { areas: [dev-only], conditions: [attribution] }\n";
  const exception = (fields: string): string => `${OK_LICENSE}exceptions:\n  - { ${fields} }\n`;
  const FULL = "ecosystem: npm, package: p, license: MIT, justification: j";

  it.each([
    ["an empty document", "", `${F}: document must be a mapping`],
    ["a list document", "- a", `${F}: document must be a mapping`],
    ["a scalar document", "text", `${F}: document must be a mapping`],
    ["missing licenses", "exceptions: []", `${F}: licenses must be a mapping`],
    ["null licenses", "licenses:", `${F}: licenses must be a mapping`],
    ["list licenses", "licenses: [a]", `${F}: licenses must be a mapping`],
    ["scalar licenses", "licenses: x", `${F}: licenses must be a mapping`],
    ["a scalar rule", "licenses:\n  MIT: x", `${F}: license MIT must be a mapping`],
    ["a null rule", "licenses:\n  MIT:", `${F}: license MIT must be a mapping`],
    ["a list rule", "licenses:\n  MIT: [a]", `${F}: license MIT must be a mapping`],
    [
      "missing areas",
      "licenses:\n  MIT: { conditions: [] }",
      `${F}: MIT.areas must be a list of strings`,
    ],
    [
      "scalar areas",
      "licenses:\n  MIT: { areas: dev-only, conditions: [] }",
      `${F}: MIT.areas must be a list of strings`,
    ],
    [
      "numeric areas",
      "licenses:\n  MIT: { areas: [1], conditions: [] }",
      `${F}: MIT.areas must be a list of strings`,
    ],
    [
      "mixed areas",
      "licenses:\n  MIT: { areas: [dev-only, 1], conditions: [] }",
      `${F}: MIT.areas must be a list of strings`,
    ],
    [
      "missing conditions",
      "licenses:\n  MIT: { areas: [dev-only] }",
      `${F}: MIT.conditions must be a list of strings`,
    ],
    [
      "numeric conditions",
      "licenses:\n  MIT: { areas: [dev-only], conditions: [1] }",
      `${F}: MIT.conditions must be a list of strings`,
    ],
    [
      "an unknown area",
      "licenses:\n  MIT: { areas: [x], conditions: [] }",
      `${F}: MIT has unknown area "x"`,
    ],
    [
      "an unknown condition",
      "licenses:\n  MIT: { areas: [dev-only], conditions: [y] }",
      `${F}: MIT has unknown condition "y"`,
    ],
    ["scalar exceptions", `${OK_LICENSE}exceptions: nope`, `${F}: exceptions must be a list`],
    ["a scalar exception", `${OK_LICENSE}exceptions:\n  - x`, `${F}: exception must be a mapping`],
  ])("rejects %s", (_name, text, message) => {
    expect(() => parseMatrix(text)).toThrow(new Error(message));
  });

  const INCOMPLETE = `${F}: every exception needs ecosystem (npm|nuget), package, license and justification`;
  it.each([
    ["a bad ecosystem", FULL.replace("npm", "pip")],
    ["a missing ecosystem", FULL.replace("ecosystem: npm, ", "")],
    ["a missing package", FULL.replace("package: p, ", "")],
    ["an empty package", FULL.replace("package: p", 'package: ""')],
    ["a numeric package", FULL.replace("package: p", "package: 5")],
    ["a missing license", FULL.replace("license: MIT, ", "")],
    ["an empty license", FULL.replace("license: MIT", 'license: ""')],
    ["a numeric license", FULL.replace("license: MIT", "license: 5")],
    ["a missing justification", FULL.replace(", justification: j", "")],
    ["an empty justification", FULL.replace("justification: j", 'justification: ""')],
    ["a numeric justification", FULL.replace("justification: j", "justification: 5")],
  ])("rejects an exception with %s", (_name, fields) => {
    expect(() => parseMatrix(exception(fields))).toThrow(new Error(INCOMPLETE));
  });

  it("accepts both ecosystems and returns the parsed content", () => {
    const parsed = parseMatrix(
      `${OK_LICENSE}exceptions:\n  - { ${FULL} }\n  - { ${FULL.replace("npm", "nuget")} }\n`,
    );
    expect(parsed.exceptions.map((e) => e.ecosystem)).toEqual(["npm", "nuget"]);
    expect(parsed.exceptions[0]).toEqual({
      ecosystem: "npm",
      package: "p",
      license: "MIT",
      justification: "j",
    });
    expect(parsed.licenses.get("MIT")).toEqual({
      areas: ["dev-only"],
      conditions: ["attribution"],
    });
  });

  it("rejects an exception that uses an unlisted license", () => {
    expect(() => parseMatrix(exception(FULL.replace("license: MIT", "license: X")))).toThrow(
      new Error(`${F}: exception for p uses unlisted license X`),
    );
  });

  it("reads the matrix file from the repository root", async () => {
    const dir = await mkdtemp(join(tmpdir(), "matrix-"));
    try {
      await writeFile(join(dir, F), OK_LICENSE);
      expect([...(await loadMatrix(dir)).licenses.keys()]).toEqual(["MIT"]);
    } finally {
      await rm(dir, { recursive: true, force: true });
    }
  });
});

const matrix = parseMatrix(`
licenses:
  MIT: { areas: [mit-parts, agpl-parts, dev-only], conditions: [attribution] }
  Apache-2.0: { areas: [mit-parts, agpl-parts, dev-only], conditions: [attribution] }
  GPL-3.0-only: { areas: [agpl-parts, dev-only], conditions: [source-offer] }
  Odd+Id: { areas: [mit-parts], conditions: [] }
exceptions:
  - { ecosystem: npm, package: Special, license: Apache-2.0, justification: j }
`);

const unlisted = (id: string): string => `license "${id}" is not listed in ${F}`;
const notAllowed = (id: string, area: string): string =>
  `license "${id}" is not allowed in ${area}`;

describe("explainExpression", () => {
  it.each([
    ["MIT", undefined],
    ["  MIT  ", undefined],
    ["(MIT)", undefined],
    ["( MIT )", undefined],
    ["((MIT))", undefined],
    ["(\tMIT\n)", undefined],
    ["MIT   OR   WTFPL", undefined],
    ["WTFPL\tOR\nMIT", undefined],
    ["(WTFPL OR MIT)", undefined],
    ["(WTFPL) OR (MIT)", undefined],
    ["(MIT OR WTFPL) AND (Apache-2.0 OR Beerware)", undefined],
    ["MIT AND Apache-2.0 AND MIT", undefined],
    ["MIT WITH Classpath-exception-2.0", undefined],
    ["MIT   WITH   Classpath-exception-2.0", undefined],
    ["MIT+", undefined],
    ["(MIT+ WITH X)", undefined],
    ["Odd+Id", undefined],
    ["", unlisted("")],
    ["MIT AND", unlisted("")],
    ["WTFPL OR", `${unlisted("WTFPL")}; ${unlisted("")}`],
    [
      "MIT AND WTFPL OR GPL-3.0-only",
      `${unlisted("WTFPL")}; ${notAllowed("GPL-3.0-only", "mit-parts")}`,
    ],
    ["MIT OR WTFPL AND Beerware", undefined],
    ["WTFPL WITH Exception OR MIT", undefined],
    ["MIT WITH Exception AND WTFPL", unlisted("WTFPL")],
    ["WTFPL", unlisted("WTFPL")],
    ["(WTFPL)", unlisted("WTFPL")],
    ["WTFPL+", unlisted("WTFPL")],
    ["WTFPL WITH Exception", unlisted("WTFPL")],
    ["WTFPL OR Beerware", `${unlisted("WTFPL")}; ${unlisted("Beerware")}`],
    ["(WTFPL OR Beerware)", `${unlisted("WTFPL")}; ${unlisted("Beerware")}`],
    ["(WTFPL) OR (Beerware)", `${unlisted("WTFPL")}; ${unlisted("Beerware")}`],
    ["WTFPL AND Beerware", unlisted("WTFPL")],
    ["MIT AND WTFPL", unlisted("WTFPL")],
    ["(MIT) AND (WTFPL)", unlisted("WTFPL")],
    ["(WTFPL) AND (MIT)", unlisted("WTFPL")],
    ["MIT AND (WTFPL OR Beerware)", `${unlisted("WTFPL")}; ${unlisted("Beerware")}`],
    ["(MIT AND WTFPL) OR Beerware", `${unlisted("WTFPL")}; ${unlisted("Beerware")}`],
    ["GPL-3.0-only OR WTFPL", `${notAllowed("GPL-3.0-only", "mit-parts")}; ${unlisted("WTFPL")}`],
    ["MIT AND GPL-3.0-only", notAllowed("GPL-3.0-only", "mit-parts")],
    ["(GPL-3.0-only) AND (WTFPL)", notAllowed("GPL-3.0-only", "mit-parts")],
    ["GPL-3.0-only+", notAllowed("GPL-3.0-only", "mit-parts")],
    ["GPL-3.0-only WITH Classpath-exception-2.0", notAllowed("GPL-3.0-only", "mit-parts")],
  ])("evaluates %s for mit-parts", (expression, expected) => {
    expect(explainExpression(matrix, expression, "mit-parts")).toBe(expected);
  });

  it("allows copyleft in the AGPL part and rejects an area that is not listed", () => {
    expect(explainExpression(matrix, "GPL-3.0-only", "agpl-parts")).toBeUndefined();
    expect(explainExpression(matrix, "Odd+Id", "agpl-parts")).toBe(
      notAllowed("Odd+Id", "agpl-parts"),
    );
  });
});

describe("findException", () => {
  it("matches ecosystem and name case-insensitively", () => {
    expect(findException(matrix, "npm", "SPECIAL")?.package).toBe("Special");
    expect(findException(matrix, "npm", "special")?.license).toBe("Apache-2.0");
    expect(findException(matrix, "nuget", "Special")).toBeUndefined();
    expect(findException(matrix, "npm", "Specia")).toBeUndefined();
  });
});

describe("checkDependency messages", () => {
  const dep = (license: string | undefined, areas: Dependency["areas"]): Dependency => ({
    ecosystem: "npm",
    name: "pkg",
    version: "1.2.3",
    license,
    areas,
  });

  it("describes a missing license", () => {
    expect(checkDependency(matrix, dep(undefined, new Set(["mit-parts"])))).toEqual([
      `npm pkg@1.2.3: no license declared; add an exception with justification to ${F}`,
    ]);
    expect(checkDependency(matrix, dep("", new Set(["mit-parts"])))).toHaveLength(1);
    expect(checkDependency(matrix, dep(" \t", new Set(["mit-parts"])))).toHaveLength(1);
  });

  it("describes each violating area and skips allowed ones", () => {
    expect(
      checkDependency(
        matrix,
        dep("GPL-3.0-only", new Set(["mit-parts", "agpl-parts", "dev-only"])),
      ),
    ).toEqual([
      `npm pkg@1.2.3 (GPL-3.0-only) used in mit-parts: ${notAllowed("GPL-3.0-only", "mit-parts")}`,
    ]);
  });

  it("uses the license of an exception instead of the declared one", () => {
    const special = { ...dep("GPL-3.0-only", new Set(["mit-parts"])), name: "special" };
    expect(checkDependency(matrix, special)).toEqual([]);
    expect(checkDependency(matrix, { ...special, license: undefined })).toEqual([]);
  });
});
