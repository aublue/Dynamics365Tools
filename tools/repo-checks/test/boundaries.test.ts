// SPDX-License-Identifier: AGPL-3.0-only
import { execFileSync } from "node:child_process";
import { mkdir, mkdtemp, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { collectDependencies, complianceSteps, trackedFiles } from "../src/compliance.ts";
import { checkSpdx, expectedLicense, findSpdxId } from "../src/spdx.ts";
import { checkTsBoundary, importSpecifiers } from "../src/ts-boundary.ts";

let root = "";
beforeEach(async () => {
  root = await mkdtemp(join(tmpdir(), "boundaries-"));
});
afterEach(async () => {
  await rm(root, { recursive: true, force: true });
});

async function put(path: string, content: string): Promise<void> {
  await mkdir(dirname(join(root, path)), { recursive: true });
  await writeFile(join(root, path), content);
}

const pkg = (name: string | undefined, license: string | undefined, extra: object = {}): string =>
  JSON.stringify({ name, license, ...extra });

describe("spdx details", () => {
  it("treats generated folders at the repository root as MIT", () => {
    expect(expectedLicense("generated/a.cs")).toBe("MIT");
    expect(expectedLicense("Generated/a.cs")).toBe("MIT");
    expect(expectedLicense("src/tools/x/notgenerated/a.cs")).toBe("AGPL-3.0-only");
  });

  it("reads the id up to the end of the line and without a space after the colon", () => {
    expect(findSpdxId("// SPDX-License-Identifier: MIT\nextra\n")).toBe("MIT");
    expect(findSpdxId("// SPDX-License-Identifier:MIT\n")).toBe("MIT");
  });

  it("reports the file with its expected license", async () => {
    await put("tools/a/x.ts", "// SPDX-License-Identifier: MIT\n");
    expect(await checkSpdx(root, ["tools/a/x.ts"])).toEqual([
      "tools/a/x.ts: SPDX id MIT does not match its folder (expected AGPL-3.0-only)",
    ]);
    await put("tools/a/y.ts", "export {};\n");
    expect(await checkSpdx(root, ["tools/a/y.ts"])).toEqual([
      "tools/a/y.ts: missing SPDX-License-Identifier in the first 5 lines",
    ]);
  });
});

describe("import specifier extraction", () => {
  it("handles missing whitespace and spaced calls", () => {
    expect(importSpecifiers('export*from"./a";import"b";require ( "c" );import ( "d" )')).toEqual([
      "./a",
      "b",
      "c",
      "d",
    ]);
  });

  it("ignores look-alike calls and plain strings", () => {
    expect(importSpecifiers('requireFoo("x"); important("z")')).toEqual([]);
  });
});

describe("ts boundary details", () => {
  const files = (...more: string[]): string[] => ["tools/repo-checks/package.json", ...more];

  async function setup(): Promise<void> {
    await put("tools/repo-checks/package.json", pkg("@d365tools/repo-checks", "AGPL-3.0-only"));
    await put("tools/plain/package.json", pkg("plain-agpl", "AGPL-3.0-only"));
  }

  it("flags deep imports of AGPL packages, scoped or not", async () => {
    await setup();
    await put("src/runtime/ts/a/package.json", pkg("@d365tools/a", "MIT"));
    await put(
      "src/runtime/ts/a/index.ts",
      'import "plain-agpl/deep/file.js";\nimport "@d365tools/repo-checks/deep";\nimport "other/deep";\n',
    );
    expect(
      await checkTsBoundary(
        root,
        files(
          "tools/plain/package.json",
          "src/runtime/ts/a/package.json",
          "src/runtime/ts/a/index.ts",
        ),
      ),
    ).toEqual([
      'src/runtime/ts/a/index.ts: imports AGPL package "plain-agpl"',
      'src/runtime/ts/a/index.ts: imports AGPL package "@d365tools/repo-checks"',
    ]);
  });

  it("only treats packages outside the MIT roots with an AGPL license as AGPL", async () => {
    await setup();
    await put("tools/mit-tool/package.json", pkg("mit-tool", "MIT"));
    await put("tools/nolicense/package.json", pkg("no-license", undefined));
    await put("src/runtime/ts/odd/package.json", pkg("odd-mit-root", "AGPL-3.0-only"));
    await put("src/runtime/ts/a/package.json", pkg("@d365tools/a", "MIT"));
    await put(
      "src/runtime/ts/a/index.ts",
      'import "mit-tool";\nimport "no-license";\nimport "odd-mit-root";\nimport "../../../../tools/mit-tool/x.ts";\n',
    );
    expect(
      await checkTsBoundary(
        root,
        files(
          "tools/plain/package.json",
          "tools/mit-tool/package.json",
          "tools/nolicense/package.json",
          "src/runtime/ts/odd/package.json",
          "src/runtime/ts/a/package.json",
          "src/runtime/ts/a/index.ts",
        ),
      ),
    ).toEqual([]);
  });

  it("does not match a package that has no name", async () => {
    await put("tools/anon/package.json", pkg(undefined, "AGPL-3.0-only"));
    await put("src/runtime/ts/a/package.json", pkg("@d365tools/a", "MIT"));
    await put("src/runtime/ts/a/index.ts", 'import "undefined";\n');
    expect(
      await checkTsBoundary(root, [
        "tools/anon/package.json",
        "src/runtime/ts/a/package.json",
        "src/runtime/ts/a/index.ts",
      ]),
    ).toEqual([]);
  });

  it("matches relative imports against every AGPL directory and only at directory boundaries", async () => {
    await setup();
    await put("tools/other/package.json", pkg("other-agpl", "AGPL-3.0-only"));
    await put("src/runtime/ts/a/package.json", pkg("@d365tools/a", "MIT"));
    await put(
      "src/runtime/ts/a/index.ts",
      'import "../../../../tools/other/x.ts";\nimport "../../../../tools/other-agpl-docs/x.ts";\n',
    );
    expect(
      await checkTsBoundary(
        root,
        files(
          "tools/plain/package.json",
          "tools/other/package.json",
          "src/runtime/ts/a/package.json",
          "src/runtime/ts/a/index.ts",
        ),
      ),
    ).toEqual([
      'src/runtime/ts/a/index.ts: imports AGPL code via relative path "../../../../tools/other/x.ts"',
    ]);
  });

  it("checks only manifests and sources of MIT roots", async () => {
    await setup();
    await put(
      "tools/plain/index.ts",
      'import "@d365tools/repo-checks";\nimport "../repo-checks/x.ts";\n',
    );
    await put(
      "tools/user/package.json",
      pkg("user", "AGPL-3.0-only", { dependencies: { "plain-agpl": "1" } }),
    );
    await put("src/runtime/ts/a/package.json", pkg("@d365tools/a", "MIT"));
    await put("src/runtime/ts/a/README.md", 'import "@d365tools/repo-checks";\n');
    await put("src/runtime/ts/a/data.json", '{"from": "@d365tools/repo-checks"}\n');
    await put("src/runtime/ts/a/mod.mjs", 'import "ok";\n');
    await put("src/runtime/ts/a/view.tsx", 'import "plain-agpl";\n');
    await put("src/runtime/ts/a/legacy.js", 'require("plain-agpl");\n');
    expect(
      await checkTsBoundary(root, [
        ...files("tools/plain/package.json", "tools/plain/index.ts", "tools/user/package.json"),
        "src/runtime/ts/a/package.json",
        "src/runtime/ts/a/README.md",
        "src/runtime/ts/a/data.json",
        "src/runtime/ts/a/mod.mjs",
        "src/runtime/ts/a/view.tsx",
        "src/runtime/ts/a/legacy.js",
      ]),
    ).toEqual([
      'src/runtime/ts/a/view.tsx: imports AGPL package "plain-agpl"',
      'src/runtime/ts/a/legacy.js: imports AGPL package "plain-agpl"',
    ]);
  });

  it("ignores manifests below node_modules", async () => {
    await setup();
    await put("node_modules/x/package.json", "not json");
    expect(
      await checkTsBoundary(root, files("tools/plain/package.json", "node_modules/x/package.json")),
    ).toEqual([]);
  });
});

describe("compliance steps with real git", () => {
  const MATRIX = `licenses:
  MIT: { areas: [mit-parts, agpl-parts, dev-only], conditions: [attribution] }
`;

  function git(...args: string[]): void {
    execFileSync("git", args, { cwd: root, stdio: "ignore" });
  }

  it("lists tracked files without an empty entry", async () => {
    git("init", "-q");
    await put("a.txt", "x");
    git("add", "-A");
    expect(await trackedFiles(root)).toEqual(["a.txt"]);
  });

  it("collects npm and NuGet dependencies, skipping spike lock files", async () => {
    const cache = join(root, "cache");
    const previous = process.env["NUGET_PACKAGES"];
    process.env["NUGET_PACKAGES"] = cache;
    try {
      const lock = (name: string): string =>
        JSON.stringify({
          version: 2,
          dependencies: { net11: { [name]: { type: "Direct", resolved: "1.0.0" } } },
        });
      await put("src/runtime/dotnet/Lib/packages.lock.json", lock("Real.Pkg"));
      await put("spikes/s/packages.lock.json", lock("Spike.Pkg"));
      await put("packages.lock.json", lock("Root.Pkg"));
      await put("notes/other.json", lock("Other.Pkg"));
      const found = await collectDependencies(
        root,
        [
          "src/runtime/dotnet/Lib/packages.lock.json",
          "spikes/s/packages.lock.json",
          "packages.lock.json",
          "notes/other.json",
        ],
        [],
      );
      expect(found.map((d) => d.name)).toEqual(["Real.Pkg"]);
      await put(
        "package-lock.json",
        JSON.stringify({
          packages: {
            "": { dependencies: { left: "1" } },
            "node_modules/left": { version: "1.0.0", license: "MIT" },
          },
        }),
      );
      const withNpm = await collectDependencies(
        root,
        ["src/runtime/dotnet/Lib/packages.lock.json"],
        [],
      );
      expect(withNpm.map((d) => `${d.ecosystem}:${d.name}`)).toEqual([
        "npm:left",
        "nuget:Real.Pkg",
      ]);
    } finally {
      if (previous === undefined) {
        delete process.env["NUGET_PACKAGES"];
      } else {
        process.env["NUGET_PACKAGES"] = previous;
      }
    }
  });

  it("names each failing check and joins the findings line by line", async () => {
    git("init", "-q");
    await put("license-matrix.yml", MATRIX);
    await put(
      "package-lock.json",
      JSON.stringify({
        packages: {
          "": { devDependencies: { a: "1", b: "1" } },
          "node_modules/a": { version: "1.0.0", license: "WTFPL" },
          "node_modules/b": { version: "1.0.0", license: "Beerware" },
        },
      }),
    );
    await put("tools/a/one.ts", "export {};\n");
    await put("tools/a/two.ts", "export {};\n");
    await put("tools/repo-checks/package.json", pkg("agpl-pkg", "AGPL-3.0-only"));
    await put(
      "src/runtime/ts/m/package.json",
      pkg("m", "MIT", { dependencies: { "agpl-pkg": "1" } }),
    );
    await put("src/runtime/ts/m/index.ts", 'import "agpl-pkg";\n');
    git("add", "-A");
    const [license, spdx, boundary] = complianceSteps(root);
    await expect(license?.run()).rejects.toThrow(
      /^license check: 2 finding\(s\)\nnpm a@1\.0\.0 \(WTFPL\) used in dev-only: .*\nnpm b@1\.0\.0 \(Beerware\)/,
    );
    await expect(spdx?.run()).rejects.toThrow(
      /^spdx check: 3 finding\(s\)\nsrc\/runtime\/ts\/m\/index\.ts: missing .*\ntools\/a\/one\.ts: missing .*\ntools\/a\/two\.ts: missing /,
    );
    await expect(boundary?.run()).rejects.toThrow(
      /^ts boundary check: 2 finding\(s\)\nsrc\/runtime\/ts\/m\/package\.json: dependencies lists AGPL package "agpl-pkg"\nsrc\/runtime\/ts\/m\/index\.ts: imports AGPL package "agpl-pkg"$/,
    );
  });

  it("reports names of the compliance steps", () => {
    expect(complianceSteps(root).map((s) => s.name)).toEqual([
      "license check",
      "spdx check",
      "ts boundary check",
    ]);
  });
});
