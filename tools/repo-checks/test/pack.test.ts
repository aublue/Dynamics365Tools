// SPDX-License-Identifier: AGPL-3.0-only
import { mkdir, readdir, readFile, rm, stat, writeFile } from "node:fs/promises";
import { join } from "node:path";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { CommandOptions, Step } from "../src/runner.ts";
import { BINARY_CONTENT, createFixtureRepo, writeFiles } from "./pack-fixture.ts";

const recorded = vi.hoisted(() => new Map<string, unknown[]>());
const effects = vi.hoisted(() => new Map<string, () => Promise<void>>());

vi.mock("../src/runner.ts", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../src/runner.ts")>()),
  // Records the command line instead of spawning a process; a test may register a side effect per step.
  commandStep: (
    name: string,
    command: string,
    args: readonly string[],
    options?: CommandOptions,
  ): Step => {
    recorded.set(name, options === undefined ? [command, ...args] : [command, ...args, options]);
    return {
      name,
      run: async () => {
        await effects.get(name)?.();
        return "";
      },
    };
  },
}));

const pack = await import("../src/pack.ts");

let root = "";
beforeEach(async () => {
  recorded.clear();
  effects.clear();
  root = await createFixtureRepo();
});
afterEach(async () => {
  await rm(root, { recursive: true, force: true });
});

const read = (...parts: string[]): Promise<string> => readFile(join(root, ...parts), "utf8");
const readJson = async (...parts: string[]): Promise<unknown> =>
  JSON.parse(await read(...parts)) as unknown;

/** What `tsc` would write for the fixture packages. */
async function writeCompiled(): Promise<void> {
  await writeFiles(join(root, "artifacts", "obj", "npm", "compiled"), {
    "runtime/ts/pkg/src/index.js": "export const a = 1;\n",
    "runtime/ts/pkg/src/index.d.ts": "export declare const a = 1;\n",
    "testing/ts/fake/src/index.js": "export const b = 2;\n",
  });
}

describe("discovery", () => {
  it("reads the version", async () => {
    expect(await pack.readPackContext(root)).toEqual({ root, version: "1.2.3" });
  });

  it("finds the public npm packages, sorted by folder", async () => {
    const packages = await pack.findNpmPackages(root);

    expect(packages.map((p) => [p.dir, p.manifest["name"]])).toEqual([
      ["src/runtime/ts/pkg", "@d365tools/pkg"],
      ["src/testing/ts/fake", "@d365tools/fake"],
    ]);
  });

  it("finds the packable projects of the solution", async () => {
    expect(await pack.findPackableProjects(root)).toEqual(["src/a/A.csproj"]);
  });

  it("lists tracked and untracked template files but not ignored ones", async () => {
    expect(await pack.templateFiles(root)).toEqual([
      "templates/dataverse-project/.config/dotnet-tools.json",
      "templates/dataverse-project/README.md",
      "templates/dataverse-project/backend/P.csproj",
      "templates/dataverse-project/backend/key.snk",
      "templates/dataverse-project/configdata/deletions.json",
      "templates/dataverse-project/frontend/package.json",
      "templates/dataverse-project/frontend/tsconfig.json",
    ]);
  });
});

describe("npm packages", () => {
  it("compiles every package in one program", async () => {
    const packages = await pack.findNpmPackages(root);

    expect(pack.npmCompileConfig("/r", packages)).toEqual({
      extends: "/r/tsconfig.base.json",
      compilerOptions: {
        noEmit: false,
        declaration: true,
        rewriteRelativeImportExtensions: true,
        rootDir: "/r/src",
        outDir: "/r/artifacts/obj/npm/compiled",
        types: ["node", "xrm", "powerapps-component-framework"],
        lib: ["ES2022", "DOM"],
      },
      include: ["/r/src/runtime/ts/pkg/src/**/*.ts", "/r/src/testing/ts/fake/src/**/*.ts"],
    });
  });

  it("stages manifest, dist, README and the license of the area", async () => {
    const [pkg] = await pack.findNpmPackages(root);
    await writeCompiled();
    const out = join(root, "artifacts", "obj", "npm", "packages", "pkg");
    await mkdir(out, { recursive: true });
    await writeFile(join(out, "stale.txt"), "old");

    await pack.stageNpmPackage({ root, version: "1.2.3" }, pkg ?? { dir: "", manifest: {} });

    expect(pack.stagedNpmDir(root, pkg ?? { dir: "", manifest: {} })).toBe(out);
    expect((await readdir(out)).sort()).toEqual(["LICENSE", "README.md", "dist", "package.json"]);
    expect(await readJson("artifacts", "obj", "npm", "packages", "pkg", "package.json")).toEqual({
      name: "@d365tools/pkg",
      version: "1.2.3",
      license: "MIT",
      exports: { ".": { types: "./dist/index.d.ts", default: "./dist/index.js" } },
      types: "./dist/index.d.ts",
      files: ["dist"],
      dependencies: { "@d365tools/fake": "1.2.3" },
      publishConfig: { access: "public", provenance: true },
    });
    expect(await read("artifacts", "obj", "npm", "packages", "pkg", "dist", "index.d.ts")).toBe(
      "export declare const a = 1;\n",
    );
    expect(await read("artifacts", "obj", "npm", "packages", "pkg", "LICENSE")).toBe(
      "runtime license\n",
    );
    expect(await read("artifacts", "obj", "npm", "packages", "pkg", "README.md")).toBe("# pkg\n");
  });
});

describe("template", () => {
  const out = (): string => join(root, "staged");

  async function stage(): Promise<void> {
    await pack.stageTemplate(
      { root, version: "1.2.3" },
      [...(await pack.templateFiles(root)), "templates/other/file.txt"],
      out(),
    );
  }

  it("swaps repository references and pins versions", async () => {
    await mkdir(out(), { recursive: true });
    await writeFile(join(out(), "stale.txt"), "old");

    await stage();

    const staged = (...parts: string[]): Promise<string> => readFile(join(out(), ...parts), "utf8");
    expect(await staged("backend", "P.csproj")).toBe(
      '<Project>\n  <PackageReference Include="D365Tools.Runtime.Plugins" />\n</Project>\n',
    );
    expect(JSON.parse(await staged("frontend", "package.json"))).toEqual({
      name: "frontend",
      dependencies: { "@d365tools/pkg": "1.2.3" },
      devDependencies: { vitest: "5.1.2" },
    });
    expect(await staged("frontend", "package.json")).toMatch(/^\{\n {2}"name"[\s\S]*\}\n$/);
    expect(await staged("frontend", "tsconfig.json")).toBe(
      '{ "extends": "../tsconfig.base.json" }\n',
    );
    expect(JSON.parse(await staged(".config", "dotnet-tools.json"))).toEqual({
      tools: { "d365tools.cli": { version: "1.2.3" } },
    });
    expect(await staged(".config", "dotnet-tools.json")).toMatch(/^\{\n {2}"tools"[\s\S]*\}\n$/);
    expect(await staged("configdata", "deletions.json")).toBe('{\n  "items": []\n}\n');
    expect(await staged("README.md")).toBe("Paths like ../../../x are only prose here.\n");
    expect(await readFile(join(out(), "backend", "key.snk"))).toEqual(BINARY_CONTENT);
    expect(await staged("tsconfig.base.json")).toBe('{ "compilerOptions": {} }\n');
    expect(await staged(".editorconfig")).toBe("root = true\n");
    expect(await staged("global.json")).toBe('{ "sdk": {} }\n');
    expect(await staged("nuget.config")).toBe("<configuration />\n");
    expect(await staged("Directory.Packages.props")).toBe(
      '<V>1.2.3</V><P Include="Jint" Version="4.0.0" />\n',
    );
    expect(await staged(".github", "x.yml")).toBe("version: 1.2.3\n");
    expect(JSON.parse(await staged("package.json"))).toEqual({
      name: "project",
      workspaces: ["frontend"],
      devDependencies: { vitest: "5.1.2" },
    });
    await expect(stat(join(out(), "stale.txt"))).rejects.toThrow();
    await expect(stat(join(out(), "file.txt"))).rejects.toThrow();
    await expect(stat(join(out(), "ignored.txt"))).rejects.toThrow();
  });

  it("refuses references that leave the template", async () => {
    await writeFiles(root, {
      "templates/dataverse-project/frontend/a.ts":
        'import "../../../../src/x.ts";\nimport "../../y.ts";\n',
    });

    await expect(stage()).rejects.toThrow(
      'frontend/a.ts: references outside the template: ../../../../src/x.ts";, ../../y.ts";',
    );
  });

  it("checks root-level files from the template root", async () => {
    await writeFiles(root, { "templates/dataverse-project/a.ts": 'import "../x.ts";\n' });

    await expect(stage()).rejects.toThrow("a.ts: references outside the template: ../x.ts");
  });
});

describe("packSteps", () => {
  it("packs .NET, npm and the template, then writes one SBOM per package", async () => {
    const steps = await pack.packSteps({ root, version: "1.2.3" });

    expect(steps.map((s) => s.name)).toEqual([
      "clean",
      "dotnet pack",
      "npm compile",
      "npm stage",
      "npm pack",
      "template stage",
      "template pack",
      "sbom A",
      "sbom D365Tools.Templates",
      "sbom @d365tools/pkg",
      "sbom @d365tools/fake",
    ]);
    const obj = join(root, "artifacts", "obj");
    expect(Object.fromEntries(recorded)).toEqual({
      "dotnet pack": [
        "dotnet",
        "pack",
        join(root, "Dynamics365Tools.slnx"),
        "-c",
        "Release",
        "--nologo",
        "-v",
        "q",
        "-p:ContinuousIntegrationBuild=true",
      ],
      "npm compile": ["npx", "tsc", "-p", join(obj, "npm", "tsconfig.json")],
      "npm pack": [
        "npm",
        "pack",
        join(obj, "npm", "packages", "pkg"),
        join(obj, "npm", "packages", "fake"),
        "--ignore-scripts",
        "--silent",
        "--pack-destination",
        join(root, "artifacts", "packages"),
      ],
      "template pack": [
        "dotnet",
        "pack",
        join(root, "templates", "packaging", "D365Tools.Templates.csproj"),
        "-c",
        "Release",
        "--nologo",
        "-v",
        "q",
        "-p:ContinuousIntegrationBuild=true",
        `-p:TemplateStagingDir=${join(obj, "template", "dataverse-project")}/`,
      ],
      "sbom A": [
        "dotnet",
        "tool",
        "run",
        "dotnet-CycloneDX",
        join(root, "src", "a", "A.csproj"),
        "--output",
        join(root, "artifacts", "packages", "sbom"),
        "--filename",
        "A.cdx.json",
        "--output-format",
        "Json",
        "--spec-version",
        "1.6",
      ],
      "sbom D365Tools.Templates": expect.arrayContaining([
        join(root, "templates", "packaging", "D365Tools.Templates.csproj"),
        "D365Tools.Templates.cdx.json",
      ]) as unknown,
      "sbom @d365tools/pkg": [
        "npx",
        "cyclonedx-npm",
        "--ignore-npm-errors",
        "--workspace",
        "@d365tools/pkg",
        "--output-format",
        "JSON",
        "--spec-version",
        "1.6",
        "--output-file",
        join(root, "artifacts", "packages", "sbom", "d365tools-pkg.cdx.json"),
      ],
      "sbom @d365tools/fake": expect.arrayContaining([
        join(root, "artifacts", "packages", "sbom", "d365tools-fake.cdx.json"),
      ]) as unknown,
    });
  });

  it("cleans the output, compiles and stages everything", async () => {
    await writeFiles(root, { "artifacts/packages/old.nupkg": "x", "artifacts/obj/old.txt": "x" });
    effects.set("npm compile", writeCompiled);

    const result = await pack.runPack(root);

    expect(result.steps.filter((s) => !s.ok)).toEqual([]);
    expect(result.steps.find((s) => s.name === "clean")?.output).toBe("");
    await expect(stat(join(root, "artifacts", "packages", "old.nupkg"))).rejects.toThrow();
    await expect(stat(join(root, "artifacts", "obj", "old.txt"))).rejects.toThrow();
    expect(await readJson("artifacts", "obj", "npm", "tsconfig.json")).toEqual(
      pack.npmCompileConfig(root, await pack.findNpmPackages(root)),
    );
    expect(await read("artifacts", "obj", "npm", "tsconfig.json")).toMatch(
      /^\{\n {2}"extends"[\s\S]*\}\n$/,
    );
    expect(await readdir(join(root, "artifacts", "obj", "npm", "packages"))).toEqual([
      "fake",
      "pkg",
    ]);
    expect(
      await read("artifacts", "obj", "template", "dataverse-project", "backend", "P.csproj"),
    ).toContain("PackageReference");
  });
});
