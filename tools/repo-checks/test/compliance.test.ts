// SPDX-License-Identifier: AGPL-3.0-only
import { execFileSync } from "node:child_process";
import { mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { collectDependencies, complianceSteps, trackedFiles } from "../src/compliance.ts";
import {
  areaOfPath,
  collectNpm,
  collectNuget,
  mergeDependencies,
  nugetCacheDir,
  parseNuspecLicense,
  privatePackageReferences,
} from "../src/dependencies.ts";
import {
  checkDependencies,
  checkDependency,
  explainExpression,
  loadMatrix,
  parseMatrix,
  type Dependency,
} from "../src/license-matrix.ts";
import { NOTICES_FILE, renderNotices, sbomSteps, shippedDependencies } from "../src/sbom.ts";
import { checkSpdx, expectedLicense, findSpdxId } from "../src/spdx.ts";
import { checkTsBoundary, importSpecifiers } from "../src/ts-boundary.ts";

const MATRIX = `
version: 1
licenses:
  MIT: { areas: [mit-parts, agpl-parts, dev-only], conditions: [attribution] }
  Apache-2.0: { areas: [mit-parts, agpl-parts, dev-only], conditions: [attribution, notice-file] }
  GPL-3.0-only: { areas: [agpl-parts, dev-only], conditions: [source-offer] }
  LicenseRef-Vendor: { areas: [dev-only], conditions: [not-redistributed] }
exceptions:
  - { ecosystem: nuget, package: Vendor.Tool, license: LicenseRef-Vendor, justification: dev tool }
`;
const matrix = parseMatrix(MATRIX);

function areasOf(byName: ReadonlyMap<string, Dependency>, name: string): string[] {
  return [...(byName.get(name)?.areas ?? [])].sort();
}

const dep = (
  name: string,
  license: string | undefined,
  areas: Dependency["areas"] = new Set(["mit-parts"]),
  ecosystem: Dependency["ecosystem"] = "npm",
): Dependency => ({ ecosystem, name, version: "1.0.0", license, areas });

describe("license matrix parsing", () => {
  it.each([
    ["not a mapping", "- a\n- b"],
    ["bad areas", "licenses:\n  MIT: { areas: [x], conditions: [] }"],
    ["bad conditions", "licenses:\n  MIT: { areas: [dev-only], conditions: [x] }"],
    ["non-list areas", "licenses:\n  MIT: { areas: dev-only, conditions: [] }"],
    ["bad exceptions", "licenses: {}\nexceptions: nope"],
    ["incomplete exception", "licenses: {}\nexceptions:\n  - { ecosystem: npm }"],
    [
      "unlisted exception license",
      "licenses: {}\nexceptions:\n  - { ecosystem: npm, package: a, license: X, justification: y }",
    ],
  ])("rejects %s", (_name, text) => {
    expect(() => parseMatrix(text)).toThrow(/license-matrix\.yml/);
  });

  it("accepts a matrix without exceptions", () => {
    expect(parseMatrix("licenses: {}").exceptions).toEqual([]);
  });

  it("loads the repository matrix", async () => {
    const real = await loadMatrix(join(import.meta.dirname, "..", "..", ".."));
    expect(real.licenses.get("MIT")?.areas).toContain("mit-parts");
    expect(real.licenses.get("AGPL-3.0-only")?.areas).not.toContain("mit-parts");
  });
});

describe("license expressions", () => {
  it.each([
    ["MIT", "mit-parts", undefined],
    ["(MIT OR GPL-3.0-only)", "mit-parts", undefined],
    ["GPL-3.0-only OR MIT", "mit-parts", undefined],
    ["MIT AND Apache-2.0", "mit-parts", undefined],
    ["(MIT AND (Apache-2.0 OR GPL-3.0-only))", "mit-parts", undefined],
    ["MIT WITH Exception", "mit-parts", undefined],
    ["MIT+", "mit-parts", undefined],
  ] as const)("allows %s in %s", (expression, area, expected) => {
    expect(explainExpression(matrix, expression, area)).toBe(expected);
  });

  it("rejects a license that the area does not allow", () => {
    expect(explainExpression(matrix, "GPL-3.0-only", "mit-parts")).toMatch(
      /not allowed in mit-parts/,
    );
  });

  it("rejects an unlisted license", () => {
    expect(explainExpression(matrix, "WTFPL", "dev-only")).toMatch(/not listed/);
  });

  it("requires all parts of an AND and reports every OR alternative", () => {
    expect(explainExpression(matrix, "MIT AND GPL-3.0-only", "mit-parts")).toMatch(/GPL-3.0-only/);
    expect(explainExpression(matrix, "GPL-3.0-only OR WTFPL", "mit-parts")).toMatch(/;/);
  });
});

describe("dependency check", () => {
  it("fails for an unknown license", () => {
    expect(checkDependency(matrix, dep("left-pad", "WTFPL"))).toEqual([
      expect.stringContaining('license "WTFPL" is not listed'),
    ]);
  });

  it("fails when no license is declared and no exception exists", () => {
    expect(checkDependency(matrix, dep("x", undefined))[0]).toMatch(/no license declared/);
    expect(checkDependency(matrix, dep("x", "  "))[0]).toMatch(/no license declared/);
  });

  it("fails when a shipped MIT dependency is copyleft but passes for dev-only use", () => {
    expect(checkDependency(matrix, dep("g", "GPL-3.0-only"))).toHaveLength(1);
    expect(checkDependency(matrix, dep("g", "GPL-3.0-only", new Set(["dev-only"])))).toEqual([]);
  });

  it("checks every area that uses the package", () => {
    const both = dep("g", "GPL-3.0-only", new Set(["agpl-parts", "mit-parts"]));
    expect(checkDependencies(matrix, [both, dep("ok", "MIT")])).toHaveLength(1);
  });

  it("applies package exceptions case-insensitively, overriding the declared license", () => {
    const tool = dep("vendor.tool", undefined, new Set(["dev-only"]), "nuget");
    expect(checkDependency(matrix, tool)).toEqual([]);
    expect(
      checkDependency(matrix, dep("Vendor.Tool", "MIT", new Set(["mit-parts"]), "nuget")),
    ).toHaveLength(1);
    expect(checkDependency(matrix, dep("Vendor.Tool", undefined))[0]).toMatch(
      /no license declared/,
    );
  });
});

describe("npm collection", () => {
  const lock = JSON.stringify({
    packages: {
      "": { devDependencies: { devtool: "1" }, workspaces: ["src/runtime/ts/*", "tools/*"] },
      "src/runtime/ts/lib": { dependencies: { shared: "1" }, peerDependencies: { missing: "1" } },
      "tools/cli": {
        dependencies: { shared: "1", nested: "1" },
        devDependencies: { devtool: "1" },
      },
      "node_modules/@scope/lib": { resolved: "src/runtime/ts/lib", link: true },
      "node_modules/shared": { version: "1.0.0", license: "MIT", dependencies: { child: "1" } },
      "node_modules/child": {
        version: "2.0.0",
        license: ["MIT", "ISC"],
        dependencies: { shared: "1" },
      },
      "node_modules/devtool": { version: "3.0.0", license: "Apache-2.0" },
      "node_modules/nested": { version: "1.0.0", dependencies: { inner: "1" } },
      "node_modules/nested/node_modules/inner": { version: "9.0.0", license: "ISC" },
      "node_modules/orphan": { version: "1.0.0", license: "MIT" },
    },
  });
  const byName = new Map(collectNpm(lock, []).map((d) => [d.name, d]));

  it("assigns areas by workspace and propagates through transitive dependencies", () => {
    expect(areasOf(byName, "shared")).toEqual(["agpl-parts", "mit-parts"]);
    expect(areasOf(byName, "child")).toEqual(["agpl-parts", "mit-parts"]);
    expect(areasOf(byName, "devtool")).toEqual(["dev-only"]);
    expect(areasOf(byName, "inner")).toEqual(["agpl-parts"]);
    expect(areasOf(byName, "orphan")).toEqual(["dev-only"]);
  });

  it("reads license fields, including arrays and missing ones", () => {
    expect(byName.get("child")?.license).toBe("(MIT OR ISC)");
    expect(byName.get("nested")?.license).toBeUndefined();
    expect(byName.has("@scope/lib")).toBe(false);
  });

  it("flags a package without license field", () => {
    expect(checkDependencies(matrix, [...byName.values()]).join("\n")).toMatch(
      /nested@1.0.0: no license/,
    );
  });
});

describe("path areas and helpers", () => {
  it("maps paths to areas", () => {
    expect(areaOfPath("src/runtime/dotnet/X")).toBe("mit-parts");
    expect(areaOfPath("templates/p")).toBe("mit-parts");
    expect(areaOfPath("src/tools/Cli")).toBe("agpl-parts");
    expect(areaOfPath("tools/repo-checks")).toBe("agpl-parts");
    expect(areaOfPath("tests/runtime/X")).toBe("dev-only");
    expect(areaOfPath("other")).toBe("agpl-parts");
  });

  it("reads nuspec license expressions only", () => {
    expect(parseNuspecLicense('<license type="expression">MIT</license>')).toBe("MIT");
    expect(parseNuspecLicense('<license type="file">LICENSE</license>')).toBeUndefined();
    expect(parseNuspecLicense("<licenseUrl>http://x</licenseUrl>")).toBeUndefined();
  });

  it("finds private package references", () => {
    const text =
      '<PackageReference Include="A" PrivateAssets="all" /><PackageReference Include="B" /><PackageReference PrivateAssets="all" />';
    expect([...privatePackageReferences(text)]).toEqual(["a"]);
  });

  it("merges duplicates and honours NUGET_PACKAGES", () => {
    const merged = mergeDependencies([dep("a", "MIT"), dep("A", "MIT", new Set(["dev-only"]))]);
    expect(merged).toHaveLength(1);
    expect(merged[0]?.areas.size).toBe(2);
    const previous = process.env["NUGET_PACKAGES"];
    process.env["NUGET_PACKAGES"] = "/x/y";
    expect(nugetCacheDir()).toBe("/x/y");
    if (previous === undefined) {
      delete process.env["NUGET_PACKAGES"];
    } else {
      process.env["NUGET_PACKAGES"] = previous;
    }
    expect(nugetCacheDir()).toContain(".nuget");
  });
});

let root = "";
beforeEach(async () => {
  root = await mkdtemp(join(tmpdir(), "compliance-"));
});
afterEach(async () => {
  await rm(root, { recursive: true, force: true });
});

async function put(path: string, content: string): Promise<void> {
  await mkdir(dirname(join(root, path)), { recursive: true });
  await writeFile(join(root, path), content);
}

function nugetLock(direct: string[], transitive: Record<string, string[]> = {}): string {
  const section: Record<string, unknown> = {};
  for (const name of direct) {
    section[name] = {
      type: "Direct",
      resolved: "1.0.0",
      dependencies: Object.fromEntries((transitive[name] ?? []).map((t) => [t, "1.0.0"])),
    };
  }
  for (const name of Object.values(transitive).flat()) {
    section[name] = { type: "Transitive", resolved: "1.0.0" };
  }
  section["Own.Project"] = { type: "Project" };
  return JSON.stringify({ version: 2, dependencies: { net11: section } });
}

describe("nuget collection", () => {
  it("resolves licenses from the cache and separates shipped from private packages", async () => {
    await put(
      "src/runtime/dotnet/Lib/Lib.csproj",
      '<PackageReference Include="Tool.Private" PrivateAssets="all" />',
    );
    await put(
      "Directory.Build.targets",
      '<PackageReference Include="Helper" PrivateAssets="all" />',
    );
    await put(
      "src/runtime/dotnet/Lib/packages.lock.json",
      nugetLock(["Shipped.Lib", "Tool.Private", "Helper"], { "Shipped.Lib": ["Inner.Dep"] }),
    );
    await put("tests/Lib.Tests/packages.lock.json", nugetLock(["Test.Only"]));
    await put(
      ".config/dotnet-tools.json",
      JSON.stringify({ tools: { "dotnet-x": { version: "2.0.0" } } }),
    );
    const cache = join(root, "cache");
    for (const [id, version, license] of [
      ["shipped.lib", "1.0.0", "MIT"],
      ["inner.dep", "1.0.0", "Apache-2.0"],
      ["tool.private", "1.0.0", "GPL-3.0-only"],
      ["test.only", "1.0.0", "MIT"],
    ] as const) {
      await put(
        `cache/${id}/${version}/${id}.nuspec`,
        `<license type="expression">${license}</license>`,
      );
    }
    const dependencies = await collectNuget(
      root,
      ["src/runtime/dotnet/Lib/packages.lock.json", "tests/Lib.Tests/packages.lock.json"],
      async (path) => readFile(path, "utf8").catch(() => undefined),
      cache,
    );
    const byName = new Map(dependencies.map((d) => [d.name, d]));
    expect(areasOf(byName, "Shipped.Lib")).toEqual(["mit-parts"]);
    expect(areasOf(byName, "Inner.Dep")).toEqual(["mit-parts"]);
    expect(areasOf(byName, "Tool.Private")).toEqual(["dev-only"]);
    expect(areasOf(byName, "Test.Only")).toEqual(["dev-only"]);
    expect(byName.get("Helper")?.license).toBeUndefined();
    expect(byName.get("dotnet-x")?.areas).toEqual(new Set(["dev-only"]));
    expect(byName.has("Own.Project")).toBe(false);
    const problems = checkDependencies(matrix, dependencies);
    expect(problems.some((p) => p.includes("Helper"))).toBe(true);
    expect(problems.some((p) => p.includes("Tool.Private"))).toBe(false);
  });

  it("tolerates a missing lock file", async () => {
    expect(await collectNuget(root, ["nope/packages.lock.json"])).toEqual([]);
  });
});

describe("spdx check", () => {
  it("maps folders to expected ids", () => {
    expect(expectedLicense("src/runtime/ts/x/a.ts")).toBe("MIT");
    expect(expectedLicense("tests/runtime/T/a.cs")).toBe("MIT");
    expect(expectedLicense("tools/repo-checks/a.ts")).toBe("AGPL-3.0-only");
    expect(expectedLicense("src/tools/X/Generated/a.cs")).toBe("MIT");
    expect(expectedLicense("spikes/s1/a.cs")).toBeUndefined();
  });

  it("finds ids only in the first five lines", () => {
    expect(findSpdxId("// SPDX-License-Identifier: MIT\n")).toBe("MIT");
    expect(findSpdxId("1\n2\n3\n4\n5\n// SPDX-License-Identifier: MIT")).toBeUndefined();
    expect(findSpdxId("1\n2\n3\n4\n# SPDX-License-Identifier: AGPL-3.0-only")).toBe(
      "AGPL-3.0-only",
    );
  });

  it("reports missing headers, wrong ids and ignores other files", async () => {
    await put("tools/a/ok.ts", "// SPDX-License-Identifier: AGPL-3.0-only\n");
    await put("tools/a/missing.ts", "export {};\n");
    await put("src/runtime/ts/b/wrong.ts", "// SPDX-License-Identifier: AGPL-3.0-only\n");
    await put("src/tools/g/generated/gen.cs", "// SPDX-License-Identifier: AGPL-3.0-only\n");
    await put("spikes/s/free.sh", "# SPDX-License-Identifier: GPL-2.0-only\n");
    await put("docs/readme.md", "no header\n");
    const files = [
      "tools/a/ok.ts",
      "tools/a/missing.ts",
      "src/runtime/ts/b/wrong.ts",
      "src/tools/g/generated/gen.cs",
      "spikes/s/free.sh",
      "docs/readme.md",
    ];
    const findings = await checkSpdx(root, files);
    expect(findings).toHaveLength(3);
    expect(findings.join("\n")).toMatch(/missing\.ts: missing SPDX/);
    expect(findings.join("\n")).toMatch(/wrong\.ts: SPDX id AGPL-3.0-only does not match.*MIT/);
    expect(findings.join("\n")).toMatch(/gen\.cs: SPDX id AGPL-3.0-only does not match.*MIT/);
  });
});

describe("ts boundary check", () => {
  const agplPkg = JSON.stringify({ name: "@d365tools/repo-checks", license: "AGPL-3.0-only" });
  const mitPkg = (extra: object = {}): string =>
    JSON.stringify({ name: "@d365tools/logging", license: "MIT", ...extra });

  it("extracts import specifiers", () => {
    const source = `import a from "a"; export * from './b'; import "c"; const d = await import("d"); require("e");
      import type { X } from "@s/f/deep";`;
    expect(importSpecifiers(source)).toEqual(["a", "./b", "c", "d", "e", "@s/f/deep"]);
  });

  it("fails when MIT code imports an AGPL package or AGPL files", async () => {
    await put("tools/repo-checks/package.json", agplPkg);
    await put("src/runtime/ts/logging/package.json", mitPkg());
    await put(
      "src/runtime/ts/logging/src/index.ts",
      'import { x } from "@d365tools/repo-checks/src/index.ts";\nimport { y } from "../../../../../tools/repo-checks/src/y.ts";\nimport { z } from "./z.ts";\nimport "vitest";\n',
    );
    const files = [
      "tools/repo-checks/package.json",
      "src/runtime/ts/logging/package.json",
      "src/runtime/ts/logging/src/index.ts",
    ];
    const findings = await checkTsBoundary(root, files);
    expect(findings).toEqual([
      expect.stringContaining('imports AGPL package "@d365tools/repo-checks"'),
      expect.stringContaining('via relative path "../../../../../tools/repo-checks/src/y.ts"'),
    ]);
  });

  it("fails when a MIT package.json lists an AGPL package, in a template too", async () => {
    await put("tools/repo-checks/package.json", agplPkg);
    await put(
      "templates/p/frontend/package.json",
      mitPkg({ devDependencies: { "@d365tools/repo-checks": "*" } }),
    );
    const findings = await checkTsBoundary(root, [
      "tools/repo-checks/package.json",
      "templates/p/frontend/package.json",
    ]);
    expect(findings).toEqual([
      'templates/p/frontend/package.json: devDependencies lists AGPL package "@d365tools/repo-checks"',
    ]);
  });

  it("passes for clean MIT packages", async () => {
    await put("tools/repo-checks/package.json", agplPkg);
    await put("src/testing/ts/fake/package.json", mitPkg({ dependencies: { other: "1" } }));
    await put("src/testing/ts/fake/index.ts", 'import "other";\n');
    await put("tools/repo-checks/index.ts", 'import "yaml";\n');
    expect(
      await checkTsBoundary(root, [
        "tools/repo-checks/package.json",
        "tools/repo-checks/index.ts",
        "src/testing/ts/fake/package.json",
        "src/testing/ts/fake/index.ts",
      ]),
    ).toEqual([]);
  });
});

describe("git based steps", () => {
  async function initRepo(): Promise<void> {
    execFileSync("git", ["init", "-q"], { cwd: root });
    await put("license-matrix.yml", MATRIX);
    await put("package-lock.json", JSON.stringify({ packages: { "": {} } }));
    await put("tools/a/ok.ts", "// SPDX-License-Identifier: AGPL-3.0-only\n");
    execFileSync("git", ["add", "-A"], { cwd: root });
  }

  it("lists tracked files and runs all steps successfully", async () => {
    await initRepo();
    expect(await trackedFiles(root)).toContain("tools/a/ok.ts");
    expect(await collectDependencies(root, undefined, [])).toEqual([]);
    for (const step of complianceSteps(root)) {
      await expect(step.run()).resolves.toBe("");
    }
  });

  describe("build tooling workspaces", () => {
    const BUILD_MATRIX = `
version: 1
licenses:
  MIT: { areas: [mit-parts, agpl-parts, dev-only], conditions: [attribution] }
  CC-BY-4.0: { areas: [dev-only], conditions: [attribution] }
buildTooling: ["@scope/build"]
`;

    async function licenseStepWith(workspace: string, name: string): Promise<unknown> {
      await initRepo();
      await put("license-matrix.yml", BUILD_MATRIX);
      await put(
        "package-lock.json",
        JSON.stringify({
          packages: {
            "": {},
            [workspace]: { name, dependencies: { caniuse: "1" } },
            "node_modules/caniuse": { version: "1.0.0", license: "CC-BY-4.0" },
          },
        }),
      );
      execFileSync("git", ["add", "-A"], { cwd: root });
      return complianceSteps(root)[0]?.run();
    }

    it("accepts a dev-only license under a build tooling workspace", async () => {
      await expect(licenseStepWith("src/runtime/ts/build", "@scope/build")).resolves.toBe("");
    });

    it("still rejects the same license under a normal runtime workspace", async () => {
      await expect(licenseStepWith("src/runtime/ts/lib", "@scope/lib")).rejects.toThrow(
        /caniuse@1.0.0 \(CC-BY-4.0\) used in mit-parts/,
      );
    });
  });

  it("fails the steps on violations with a readable message", async () => {
    await initRepo();
    await put("tools/a/bad.ts", "export {};\n");
    await put(
      "package-lock.json",
      JSON.stringify({
        packages: {
          "": { devDependencies: { weird: "1" } },
          "node_modules/weird": { version: "1.0.0", license: "WTFPL" },
        },
      }),
    );
    execFileSync("git", ["add", "-A"], { cwd: root });
    const [license, spdx] = complianceSteps(root);
    await expect(license?.run()).rejects.toThrow(/weird@1.0.0 \(WTFPL\).*not listed/s);
    await expect(spdx?.run()).rejects.toThrow(/bad\.ts: missing SPDX/);
  });
});

describe("sbom", () => {
  const deps = [
    dep("shipped", "MIT", new Set(["agpl-parts", "mit-parts"])),
    dep("tooling", "MIT", new Set(["dev-only"])),
    dep("Vendor.Tool", undefined, new Set(["agpl-parts"]), "nuget"),
    dep("unknown", undefined, new Set(["mit-parts"])),
  ];

  it("lists only shipped dependencies in the notices", () => {
    expect(shippedDependencies(deps).map((d) => d.name)).toEqual([
      "shipped",
      "Vendor.Tool",
      "unknown",
    ]);
    const text = renderNotices(matrix, deps);
    expect(text).toContain("| shipped | 1.0.0 | npm | MIT | agpl-parts, mit-parts | attribution |");
    expect(text).toContain(
      "| Vendor.Tool | 1.0.0 | nuget | LicenseRef-Vendor | agpl-parts | not-redistributed |",
    );
    expect(text).toContain("| unknown | 1.0.0 | npm | unknown | mit-parts |  |");
    expect(text).not.toContain("| tooling |");
  });

  it("defines the SBOM steps and writes the notices", async () => {
    await put("license-matrix.yml", MATRIX);
    await put("package-lock.json", JSON.stringify({ packages: { "": {} } }));
    execFileSync("git", ["init", "-q"], { cwd: root });
    const steps = sbomSteps(root);
    expect(steps.map((s) => s.name)).toEqual([
      "sbom directory",
      "sbom npm",
      "sbom dotnet",
      "third-party notices",
    ]);
    await steps[0]?.run();
    await steps[3]?.run();
    expect(await readFile(join(root, "reports", "sbom", NOTICES_FILE), "utf8")).toContain(
      "# Third-party notices",
    );
  });
});
