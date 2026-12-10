// SPDX-License-Identifier: AGPL-3.0-only
import { mkdir, mkdtemp, rm, writeFile } from "node:fs/promises";
import { homedir, tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import {
  areaOfPath,
  collectNpm,
  collectNuget,
  collectNugetProject,
  mergeDependencies,
  nugetCacheDir,
  parseNuspecLicense,
  readIfExists,
} from "../src/dependencies.ts";
import type { Area, Dependency } from "../src/license-matrix.ts";

const lockOf = (packages: Record<string, unknown>): string => JSON.stringify({ packages });

/** `name@version` to the sorted areas, for every collected package. */
function areaMap(lockText: string): Record<string, string[]> {
  return Object.fromEntries(
    collectNpm(lockText, []).map((d) => [`${d.name}@${d.version}`, [...d.areas].sort()]),
  );
}

describe("areaOfPath", () => {
  it.each([
    ["tests", "dev-only"],
    ["tests/", "dev-only"],
    ["tests\\runtime\\X", "dev-only"],
    ["src/runtime", "mit-parts"],
    ["src/runtime/", "mit-parts"],
    ["src\\runtime\\dotnet\\X", "mit-parts"],
    ["src/testing/ts/fake", "mit-parts"],
    ["templates", "mit-parts"],
    ["templates/", "mit-parts"],
    ["tools/cli", "agpl-parts"],
    ["src/tools/cli", "agpl-parts"],
    ["srcx/runtime/y", "agpl-parts"],
  ])("maps %s to %s", (path, area) => {
    expect(areaOfPath(path)).toBe(area);
  });
});

describe("collectNpm", () => {
  it("resolves dependencies like node: nested first, then walking up", () => {
    const areas = areaMap(
      lockOf({
        "": { dependencies: { top: "1" } },
        "tools/cli": { dependencies: { a: "1", missing: "1" } },
        "node_modules/top": { version: "1.0.0" },
        "node_modules/a": { version: "1.0.0", dependencies: { b: "1", x: "1", ghost: "1" } },
        "node_modules/a/node_modules/b": { version: "2.0.0", dependencies: { x: "1", y: "1" } },
        "node_modules/a/node_modules/x": { version: "3.0.0" },
        "node_modules/b": { version: "1.0.0" },
        "node_modules/x": { version: "4.0.0" },
        "node_modules/y": { version: "5.0.0" },
      }),
    );
    expect(areas).toEqual({
      "top@1.0.0": ["dev-only"],
      "a@1.0.0": ["agpl-parts"],
      "b@2.0.0": ["agpl-parts"],
      "x@3.0.0": ["agpl-parts"],
      "y@5.0.0": ["agpl-parts"],
      "b@1.0.0": ["dev-only"],
      "x@4.0.0": ["dev-only"],
    });
  });

  it("does not treat packages that nothing references as roots of the graph", () => {
    const areas = areaMap(
      lockOf({
        "node_modules/orphan": { version: "1.0.0", dependencies: { child: "1" } },
        "node_modules/child": { version: "1.0.0" },
      }),
    );
    expect(areas).toEqual({ "orphan@1.0.0": ["dev-only"], "child@1.0.0": ["dev-only"] });
  });

  it("terminates on cycles and reports each area once", () => {
    const areas = areaMap(
      lockOf({
        "": { devDependencies: { a: "1" } },
        "src/runtime/ts/lib": { dependencies: { a: "1" } },
        "tools/cli": { dependencies: { a: "1" } },
        "node_modules/a": { version: "1.0.0", dependencies: { b: "1" } },
        "node_modules/b": { version: "1.0.0", dependencies: { a: "1" } },
      }),
    );
    expect(areas).toEqual({
      "a@1.0.0": ["agpl-parts", "dev-only", "mit-parts"],
      "b@1.0.0": ["agpl-parts", "dev-only", "mit-parts"],
    });
  });

  it("follows optional and peer dependencies but not dev dependencies of packages", () => {
    const areas = areaMap(
      lockOf({
        "tools/cli": { dependencies: { a: "1" } },
        "node_modules/a": {
          version: "1.0.0",
          optionalDependencies: { opt: "1" },
          peerDependencies: { peer: "1" },
          devDependencies: { dev: "1" },
        },
        "node_modules/opt": { version: "1.0.0" },
        "node_modules/peer": { version: "1.0.0" },
        "node_modules/dev": { version: "1.0.0" },
      }),
    );
    expect(areas).toEqual({
      "a@1.0.0": ["agpl-parts"],
      "opt@1.0.0": ["agpl-parts"],
      "peer@1.0.0": ["agpl-parts"],
      "dev@1.0.0": ["dev-only"],
    });
  });

  it("treats root dependencies and workspace dev dependencies as dev-only", () => {
    const areas = areaMap(
      lockOf({
        "": { dependencies: { r: "1" } },
        "src/runtime/ts/lib": { devDependencies: { d: "1" } },
        "node_modules/r": { version: "1.0.0" },
        "node_modules/d": { version: "1.0.0" },
      }),
    );
    expect(areas).toEqual({ "r@1.0.0": ["dev-only"], "d@1.0.0": ["dev-only"] });
  });

  it("treats production dependencies of build-tooling workspaces as dev-only", () => {
    const lock = lockOf({
      "src/runtime/ts/build": { name: "@scope/build", dependencies: { tool: "1" } },
      "src/runtime/ts/lib": { name: "@scope/lib", dependencies: { shipped: "1" } },
      "node_modules/tool": { version: "1.0.0", dependencies: { deep: "1" } },
      "node_modules/deep": { version: "1.0.0" },
      "node_modules/shipped": { version: "1.0.0" },
    });
    const areas = Object.fromEntries(
      collectNpm(lock, ["@scope/build"]).map((d) => [d.name, [...d.areas]]),
    );
    expect(areas).toEqual({
      tool: ["dev-only"],
      deep: ["dev-only"],
      shipped: ["mit-parts"],
    });
  });

  it("skips workspace links as packages and as graph nodes", () => {
    const lock = lockOf({
      "tools/cli": { dependencies: { "@scope/lib": "1", real: "1" } },
      "node_modules/@scope/lib": { resolved: "src/runtime/ts/lib", link: true },
      "node_modules/real": { version: "1.0.0", dependencies: { "@scope/lib": "1" } },
    });
    expect(collectNpm(lock, []).map((d) => d.name)).toEqual(["real"]);
  });

  it("reads versions and licenses, with placeholders for missing values", () => {
    const found = collectNpm(
      lockOf({
        "tools/cli": { dependencies: { a: "1", b: "1" } },
        "node_modules/a": { version: "1.2.3", license: "MIT" },
        "node_modules/b": { license: ["MIT", "ISC"] },
      }),
      [],
    );
    expect(found.map((d) => [d.ecosystem, d.name, d.version, d.license])).toEqual([
      ["npm", "a", "1.2.3", "MIT"],
      ["npm", "b", "?", "(MIT OR ISC)"],
    ]);
  });

  it("derives scoped and nested package names from the lock key", () => {
    const names = collectNpm(
      lockOf({
        "tools/cli": { dependencies: { "@s/p": "1" } },
        "node_modules/@s/p": { version: "1.0.0", dependencies: { n: "1" } },
        "node_modules/@s/p/node_modules/n": { version: "1.0.0" },
      }),
      [],
    ).map((d) => d.name);
    expect(names).toEqual(["@s/p", "n"]);
  });
});

describe("parseNuspecLicense", () => {
  it.each([
    ['<license type="expression">MIT</license>', "MIT"],
    ['<license   type="expression"  >  MIT OR ISC \n</license>', "MIT OR ISC"],
    ['<license\ntype="expression">Apache-2.0</license>', "Apache-2.0"],
    ['<license type="file">LICENSE.txt</license>', undefined],
    ['<license type="expression"x>MIT</license>', undefined],
    ['<license type="expression"></license>', undefined],
    ["", undefined],
    [undefined, undefined],
  ])("reads %j", (text, expected) => {
    expect(parseNuspecLicense(text)).toBe(expected);
  });
});

describe("nugetCacheDir", () => {
  it("honours NUGET_PACKAGES and defaults to the user cache", () => {
    const previous = process.env["NUGET_PACKAGES"];
    try {
      process.env["NUGET_PACKAGES"] = "/custom/cache";
      expect(nugetCacheDir()).toBe("/custom/cache");
      delete process.env["NUGET_PACKAGES"];
      expect(nugetCacheDir()).toBe(join(homedir(), ".nuget", "packages"));
    } finally {
      if (previous !== undefined) {
        process.env["NUGET_PACKAGES"] = previous;
      }
    }
  });
});

describe("collectNugetProject", () => {
  const lockText = (sections: Record<string, Record<string, unknown>>): string =>
    JSON.stringify({ version: 2, dependencies: sections });
  const areaOf = (found: { name: string; areas: Set<Area> }[]): Record<string, string[]> =>
    Object.fromEntries(found.map((p) => [p.name, [...p.areas].sort()]));

  it("walks the closure of shipped direct packages case-insensitively and with cycles", () => {
    const found = collectNugetProject({
      dir: "src/runtime/dotnet/Lib",
      projectTexts: ['<PackageReference Include="Private.Tool" PrivateAssets="all" />'],
      lockText: lockText({
        net11: {
          "Shipped.Lib": {
            type: "Direct",
            resolved: "1.0.0",
            dependencies: { "inner.dep": "1", "not.in.lock": "1" },
          },
          "Inner.Dep": {
            type: "Transitive",
            resolved: "1.0.0",
            dependencies: { "SHIPPED.LIB": "1" },
          },
          "Private.Tool": { type: "Direct", resolved: "1.0.0", dependencies: { "Tool.Dep": "1" } },
          "Tool.Dep": { type: "Transitive", resolved: "1.0.0" },
          "Own.Project": { type: "Project", resolved: "1.0.0" },
          "No.Version": { type: "Transitive" },
        },
      }),
    });
    expect(areaOf(found)).toEqual({
      "Shipped.Lib": ["mit-parts"],
      "Inner.Dep": ["mit-parts"],
      "Private.Tool": ["dev-only"],
      "Tool.Dep": ["dev-only"],
    });
  });

  it("does not treat transitive packages as roots of the shipped closure", () => {
    const found = collectNugetProject({
      dir: "src/runtime/dotnet/Lib",
      projectTexts: [],
      lockText: lockText({
        net11: {
          Direct: { type: "Direct", resolved: "1.0.0" },
          Floating: { type: "Transitive", resolved: "1.0.0" },
        },
      }),
    });
    expect(areaOf(found)).toEqual({ Direct: ["mit-parts"], Floating: ["dev-only"] });
  });

  it("makes everything dev-only for test projects", () => {
    const found = collectNugetProject({
      dir: "tests/runtime/Lib.Tests",
      projectTexts: [],
      lockText: lockText({ net11: { A: { type: "Direct", resolved: "1.0.0" } } }),
    });
    expect(areaOf(found)).toEqual({ A: ["dev-only"] });
  });

  it("merges the same package and version across target frameworks and unites the areas", () => {
    const found = collectNugetProject({
      dir: "tools/cli",
      projectTexts: ['<PackageReference Include="b" PrivateAssets="all" />'],
      lockText: lockText({
        net11: {
          Pkg: { type: "Direct", resolved: "1.0.0" },
          b: { type: "Direct", resolved: "2.0.0" },
        },
        net462: {
          Pkg: { type: "Transitive", resolved: "1.0.0" },
          b: { type: "Direct", resolved: "2.0.0" },
          Other: { type: "Direct", resolved: "3.0.0" },
        },
      }),
    });
    expect(found.map((p) => [p.name, p.version, [...p.areas].sort()])).toEqual([
      ["Pkg", "1.0.0", ["agpl-parts", "dev-only"]],
      ["b", "2.0.0", ["dev-only"]],
      ["Other", "3.0.0", ["agpl-parts"]],
    ]);
  });

  it("keeps different versions of one package apart", () => {
    const found = collectNugetProject({
      dir: "tools/cli",
      projectTexts: [],
      lockText: lockText({
        net11: { Pkg: { type: "Direct", resolved: "1.0.0" } },
        net462: { Pkg: { type: "Direct", resolved: "2.0.0" } },
      }),
    });
    expect(found.map((p) => p.version)).toEqual(["1.0.0", "2.0.0"]);
  });
});

describe("readIfExists", () => {
  let dir = "";
  beforeEach(async () => {
    dir = await mkdtemp(join(tmpdir(), "deps-"));
  });
  afterEach(async () => {
    await rm(dir, { recursive: true, force: true });
  });

  it("decodes UTF-8 text and returns undefined for missing files", async () => {
    await writeFile(join(dir, "a.txt"), "café");
    expect(await readIfExists(join(dir, "a.txt"))).toBe("café");
    expect(await readIfExists(join(dir, "missing.txt"))).toBeUndefined();
  });
});

describe("collectNuget file handling", () => {
  let root = "";
  beforeEach(async () => {
    root = await mkdtemp(join(tmpdir(), "deps-nuget-"));
  });
  afterEach(async () => {
    await rm(root, { recursive: true, force: true });
  });

  async function put(path: string, content: string): Promise<void> {
    await mkdir(dirname(join(root, path)), { recursive: true });
    await writeFile(join(root, path), content);
  }

  const LOCK = JSON.stringify({
    version: 2,
    dependencies: { net11: { "Some.Pkg": { type: "Direct", resolved: "1.0.0-Beta" } } },
  });

  it("reads project files and Directory.Build files from the project up to the root", async () => {
    await put("src/runtime/dotnet/Lib/Lib.csproj", "<Project/>");
    await put("src/runtime/dotnet/Lib/Shared.projitems", "<Project/>");
    await put("src/runtime/dotnet/Lib/notes.txt", "x");
    await put("src/runtime/dotnet/Lib/Lib.csproj.bak", "x");
    await put("src/runtime/dotnet/Lib/packages.lock.json", LOCK);
    const requested: string[] = [];
    await collectNuget(
      root,
      ["src/runtime/dotnet/Lib/packages.lock.json"],
      (path) => {
        requested.push(path.slice(root.length + 1));
        return Promise.resolve(path.endsWith("packages.lock.json") ? LOCK : undefined);
      },
      join(root, "cache"),
    );
    const projectFiles = requested.filter((p) => !p.startsWith("cache") && !p.includes("lock"));
    expect(projectFiles.filter((p) => /\.(csproj|projitems)$/.test(p)).sort()).toEqual([
      "src/runtime/dotnet/Lib/Lib.csproj",
      "src/runtime/dotnet/Lib/Shared.projitems",
    ]);
    expect(projectFiles.filter((p) => p.includes("Directory.Build"))).toEqual([
      "src/runtime/dotnet/Lib/Directory.Build.props",
      "src/runtime/dotnet/Lib/Directory.Build.targets",
      "src/runtime/dotnet/Directory.Build.props",
      "src/runtime/dotnet/Directory.Build.targets",
      "src/runtime/Directory.Build.props",
      "src/runtime/Directory.Build.targets",
      "src/Directory.Build.props",
      "src/Directory.Build.targets",
      "Directory.Build.props",
      "Directory.Build.targets",
    ]);
    expect(projectFiles.filter((p) => p.includes("notes") || p.includes(".bak"))).toEqual([]);
  });

  it("reads Directory.Build files for a project at the repository root", async () => {
    await put("packages.lock.json", LOCK);
    const requested: string[] = [];
    await collectNuget(
      root,
      ["packages.lock.json"],
      (path) => {
        requested.push(path.slice(root.length + 1));
        return Promise.resolve(path.endsWith("packages.lock.json") ? LOCK : undefined);
      },
      join(root, "cache"),
    );
    expect(requested.filter((p) => p.includes("Directory.Build"))).toEqual([
      "Directory.Build.props",
      "Directory.Build.targets",
    ]);
  });

  it("looks up the nuspec in the lower-case id and version folder", async () => {
    await put("tools/cli/packages.lock.json", LOCK);
    await put(
      "cache/some.pkg/1.0.0-beta/some.pkg.nuspec",
      '<license type="expression">MIT</license>',
    );
    const found = await collectNuget(
      root,
      ["tools/cli/packages.lock.json"],
      readIfExists,
      join(root, "cache"),
    );
    expect(found.map((d) => [d.name, d.version, d.license])).toEqual([
      ["Some.Pkg", "1.0.0-Beta", "MIT"],
    ]);
    const missing = await collectNuget(
      root,
      ["tools/cli/packages.lock.json"],
      readIfExists,
      join(root, "none"),
    );
    expect(missing.map((d) => d.license)).toEqual([undefined]);
  });

  it("adds the local tools as dev-only packages", async () => {
    await put(
      ".config/dotnet-tools.json",
      JSON.stringify({ tools: { "dotnet-x": { version: "2.0.0" } } }),
    );
    const found = await collectNuget(root, [], readIfExists, join(root, "cache"));
    expect(found.map((d) => [d.name, d.version, [...d.areas]])).toEqual([
      ["dotnet-x", "2.0.0", ["dev-only"]],
    ]);
  });
});

describe("mergeDependencies", () => {
  const dep = (
    name: string,
    version: string,
    areas: Area[],
    ecosystem: Dependency["ecosystem"] = "npm",
  ): Dependency => ({ ecosystem, name, version, license: "MIT", areas: new Set(areas) });

  it("unites areas of the same package and sorts by name", () => {
    const merged = mergeDependencies([
      dep("zeta", "1.0.0", ["mit-parts"]),
      dep("Alpha", "1.0.0", ["dev-only"]),
      dep("alpha", "1.0.0", ["agpl-parts"]),
    ]);
    expect(merged.map((d) => [d.name, [...d.areas].sort()])).toEqual([
      ["Alpha", ["dev-only", "agpl-parts"].sort()],
      ["zeta", ["mit-parts"]],
    ]);
  });

  it("does not merge names that differ by more than case", () => {
    const merged = mergeDependencies([
      dep("caf\u00e9", "1.0.0", ["dev-only"]),
      dep("cafe", "1.0.0", ["dev-only"]),
    ]);
    expect(merged.map((d) => d.name)).toEqual(["cafe", "caf\u00e9"]);
  });

  it("keeps different versions and ecosystems apart", () => {
    const merged = mergeDependencies([
      dep("a", "2.0.0", ["dev-only"]),
      dep("a", "1.0.0", ["dev-only"]),
      dep("a", "1.0.0", ["dev-only"], "nuget"),
    ]);
    expect(merged.map((d) => `${d.ecosystem}:${d.version}`).sort()).toEqual([
      "npm:1.0.0",
      "npm:2.0.0",
      "nuget:1.0.0",
    ]);
  });
});
