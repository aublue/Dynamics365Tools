// SPDX-License-Identifier: AGPL-3.0-only
import { execFile } from "node:child_process";
import { cp, mkdir, readdir, readFile, rm, writeFile } from "node:fs/promises";
import { dirname, join, posix, relative } from "node:path";
import { promisify } from "node:util";
import {
  applyPackReplacements,
  dropEscapingSchema,
  fillPlaceholders,
  fileStem,
  findEscapingPaths,
  nugetVersions,
  publishManifest,
  rehomeRootFiles,
  templateManifest,
  toolManifest,
  versionFromProps,
  type Dependencies,
  type Manifest,
} from "./packaging.ts";
import { commandStep, runSteps, type RunResult, type Step } from "./runner.ts";

/** Output of `npm run pack:all` (gitignored): every .nupkg and .tgz, and their SBOMs below `sbom/`. */
export const PACKAGES_DIR = join("artifacts", "packages");
/** Intermediate files of the pack steps (compiled npm packages, the staged template). */
export const PACK_OBJ_DIR = join("artifacts", "obj");
export const TEMPLATE_DIR = "templates/dataverse-project";
export const TEMPLATE_PROJECT = join("templates", "packaging", "D365Tools.Templates.csproj");
export const OVERLAY_DIR = join("templates", "packaging", "overlay");
/** Repository-root files that the packed template carries as its own root files. */
export const ROOT_FILES = ["tsconfig.base.json", "global.json", "nuget.config", ".editorconfig"];
const TEMPLATE_DEPTH = TEMPLATE_DIR.split("/").length;
const NPM_ROOTS = [join("src", "runtime", "ts"), join("src", "testing", "ts")];
const NPM_LICENSE = "MIT";
const SOLUTION = "Dynamics365Tools.slnx";

export interface NpmPackage {
  /** Folder of the workspace, relative to the repository root. */
  readonly dir: string;
  readonly manifest: Manifest;
}

export interface PackContext {
  readonly root: string;
  readonly version: string;
}

const execFileAsync = promisify(execFile);

/** Files of the template folder that git knows or would add (tracked and untracked, not ignored). */
export async function templateFiles(root: string): Promise<string[]> {
  const { stdout } = await execFileAsync(
    "git",
    ["ls-files", "-z", "--cached", "--others", "--exclude-standard", "--", TEMPLATE_DIR],
    { cwd: root, maxBuffer: 64 * 1024 * 1024 },
  );
  return stdout.split("\0").filter((file) => file !== "");
}

// Stryker disable next-line StringLiteral: equivalent, every caller also accepts the Buffer read without encoding.
const readText = (path: string): Promise<string> => readFile(path, "utf8");
const readJson = async (path: string): Promise<Manifest> =>
  JSON.parse(await readText(path)) as Manifest;
const writeJson = (path: string, value: unknown): Promise<void> =>
  writeFile(path, `${JSON.stringify(value, null, 2)}\n`);
const step = (name: string, run: () => Promise<unknown>): Step => ({
  name,
  run: async () => {
    await run();
    return "";
  },
});

export async function readPackContext(root: string): Promise<PackContext> {
  return {
    root,
    version: versionFromProps(await readText(join(root, "Directory.Build.props"))),
  };
}

/** The published npm workspaces: every package below `src/runtime/ts` and `src/testing/ts` that is not private. */
export async function findNpmPackages(root: string): Promise<NpmPackage[]> {
  const found: NpmPackage[] = [];
  for (const parent of NPM_ROOTS) {
    const entries = await readdir(join(root, parent), { withFileTypes: true });
    for (const entry of entries.filter((e) => e.isDirectory())) {
      const dir = join(parent, entry.name);
      const manifest = await readJson(join(root, dir, "package.json"));
      if (manifest["private"] !== true) {
        found.push({ dir, manifest });
      }
    }
  }
  return found;
}

/** One TypeScript program for all published packages, so cross-package imports stay bare specifiers. */
export function npmCompileConfig(root: string, packages: readonly NpmPackage[]): unknown {
  return {
    extends: join(root, "tsconfig.base.json"),
    compilerOptions: {
      noEmit: false,
      declaration: true,
      rewriteRelativeImportExtensions: true,
      rootDir: join(root, "src"),
      outDir: join(root, PACK_OBJ_DIR, "npm", "compiled"),
      types: ["node", "xrm", "powerapps-component-framework"],
      lib: ["ES2022", "DOM"],
    },
    include: packages.map((p) => join(root, p.dir, "src", "**", "*.ts")),
  };
}

/** Folder that `npm pack` packs for a package. */
export function stagedNpmDir(root: string, pkg: NpmPackage): string {
  return join(root, PACK_OBJ_DIR, "npm", "packages", posix.basename(pkg.dir));
}

/** Writes the publishable folder of one package: manifest, `dist`, README and the license of its area. */
export async function stageNpmPackage(context: PackContext, pkg: NpmPackage): Promise<void> {
  const { root, version } = context;
  const out = stagedNpmDir(root, pkg);
  await rm(out, { recursive: true, force: true });
  await mkdir(out, { recursive: true });
  await writeJson(join(out, "package.json"), publishManifest(pkg.manifest, version, NPM_LICENSE));
  const compiled = join(root, PACK_OBJ_DIR, "npm", "compiled", relative("src", pkg.dir), "src");
  await cp(compiled, join(out, "dist"), { recursive: true });
  await cp(join(root, pkg.dir, "README.md"), join(out, "README.md"));
  await cp(join(root, dirname(dirname(pkg.dir)), "LICENSE"), join(out, "LICENSE"));
}

function transformTemplateText(
  text: string,
  file: string,
  context: PackContext,
  pins: Dependencies,
): string {
  const dir = posix.dirname(file) === "." ? "" : posix.dirname(file);
  const rewritten = dropEscapingSchema(
    rehomeRootFiles(applyPackReplacements(text, file), dir, TEMPLATE_DEPTH, ROOT_FILES),
    dir,
  );
  // Documentation may describe paths relative to other folders; only files that tools read are checked.
  const escaping = file.endsWith(".md") ? [] : findEscapingPaths(rewritten, dir);
  if (escaping.length > 0) {
    throw new Error(`${file}: references outside the template: ${escaping.join(", ")}`);
  }
  if (posix.basename(file) === "package.json") {
    return `${JSON.stringify(templateManifest(JSON.parse(rewritten) as Manifest, context.version, pins), null, 2)}\n`;
  }
  if (file === ".config/dotnet-tools.json") {
    return `${JSON.stringify(toolManifest(JSON.parse(rewritten) as Manifest, context.version), null, 2)}\n`;
  }
  return rewritten;
}

/** Files below `dir`, relative to it. */
export async function listFiles(dir: string): Promise<string[]> {
  const entries = await readdir(dir, { withFileTypes: true, recursive: true });
  return entries
    .filter((entry) => entry.isFile())
    .map((entry) => relative(dir, join(entry.parentPath, entry.name)));
}

/**
 * Writes the template as it is packed: tracked files of `templates/dataverse-project` with repository references
 * swapped for package references, the root files it needs from the repository, and the overlay of files that only
 * a standalone project has (Directory.*.props, root package.json, .gitignore).
 */
export async function stageTemplate(
  context: PackContext,
  files: readonly string[],
  out: string,
): Promise<void> {
  const { root } = context;
  const rootManifest = await readJson(join(root, "package.json"));
  const pins = rootManifest["devDependencies"] as Dependencies;
  const nuget = nugetVersions(await readText(join(root, "Directory.Packages.props")));
  await rm(out, { recursive: true, force: true });
  const write = async (file: string, content: Buffer | string): Promise<void> => {
    await mkdir(dirname(join(out, file)), { recursive: true });
    await writeFile(join(out, file), content);
  };
  for (const file of files.filter((f) => f.startsWith(`${TEMPLATE_DIR}/`))) {
    const content = await readFile(join(root, file));
    const local = file.slice(TEMPLATE_DIR.length + 1);
    await write(
      local,
      content.includes(0)
        ? content
        : transformTemplateText(content.toString("utf8"), local, context, pins),
    );
  }
  for (const file of ROOT_FILES) {
    await write(file, await readFile(join(root, file)));
  }
  for (const file of await listFiles(join(root, OVERLAY_DIR))) {
    const text = fillPlaceholders(
      await readText(join(root, OVERLAY_DIR, file)),
      context.version,
      nuget,
      file,
    );
    await write(file, transformTemplateText(text, file, context, pins));
  }
}

const sbomDir = (root: string): string => join(root, PACKAGES_DIR, "sbom");

/** Packable .NET projects of the solution (`<IsPackable>true</IsPackable>`), relative to the root. */
export async function findPackableProjects(root: string): Promise<string[]> {
  const solution = await readText(join(root, SOLUTION));
  const projects = [...solution.matchAll(/<Project Path="([^"]+)"/g)].map((m) => String(m[1]));
  const packable: string[] = [];
  for (const project of projects) {
    const text = await readText(join(root, project));
    if (text.includes("<IsPackable>true</IsPackable>")) {
      packable.push(project);
    }
  }
  return packable;
}

function sbomSteps(
  root: string,
  projects: readonly string[],
  packages: readonly NpmPackage[],
): Step[] {
  const dotnet = [...projects, TEMPLATE_PROJECT].map((project) =>
    commandStep(`sbom ${posix.basename(project, ".csproj")}`, "dotnet", [
      "tool",
      "run",
      "dotnet-CycloneDX",
      join(root, project),
      "--output",
      sbomDir(root),
      "--filename",
      `${posix.basename(project, ".csproj")}.cdx.json`,
      "--output-format",
      "Json",
      "--spec-version",
      "1.6",
    ]),
  );
  const npm = packages.map((pkg) =>
    commandStep(`sbom ${String(pkg.manifest["name"])}`, "npx", [
      "cyclonedx-npm",
      "--ignore-npm-errors",
      "--workspace",
      String(pkg.manifest["name"]),
      "--output-format",
      "JSON",
      "--spec-version",
      "1.6",
      "--output-file",
      join(sbomDir(root), `${fileStem(String(pkg.manifest["name"]))}.cdx.json`),
    ]),
  );
  return [...dotnet, ...npm];
}

/**
 * `npm run pack:all`: every NuGet package (libraries, the source package, analyzers, tools), every npm package and
 * the template package into `artifacts/packages`, with a CycloneDX SBOM per package. Nothing is published.
 */
export async function packSteps(context: PackContext): Promise<Step[]> {
  const { root } = context;
  const packages = await findNpmPackages(root);
  const projects = await findPackableProjects(root);
  const npmObj = join(root, PACK_OBJ_DIR, "npm");
  const templateOut = join(root, PACK_OBJ_DIR, "template", posix.basename(TEMPLATE_DIR));
  return [
    step("clean", async () => {
      await rm(join(root, PACKAGES_DIR), { recursive: true, force: true });
      await rm(join(root, PACK_OBJ_DIR), { recursive: true, force: true });
      await mkdir(npmObj, { recursive: true });
      await writeJson(join(npmObj, "tsconfig.json"), npmCompileConfig(root, packages));
    }),
    commandStep("dotnet pack", "dotnet", [
      "pack",
      join(root, SOLUTION),
      "-c",
      "Release",
      "--nologo",
      "-v",
      "q",
      "-p:ContinuousIntegrationBuild=true",
    ]),
    commandStep("npm compile", "npx", ["tsc", "-p", join(npmObj, "tsconfig.json")]),
    step("npm stage", () => Promise.all(packages.map((pkg) => stageNpmPackage(context, pkg)))),
    commandStep("npm pack", "npm", [
      "pack",
      ...packages.map((pkg) => stagedNpmDir(root, pkg)),
      "--ignore-scripts",
      "--silent",
      "--pack-destination",
      join(root, PACKAGES_DIR),
    ]),
    step("template stage", async () => {
      await stageTemplate(context, await templateFiles(root), templateOut);
    }),
    commandStep("template pack", "dotnet", [
      "pack",
      join(root, TEMPLATE_PROJECT),
      "-c",
      "Release",
      "--nologo",
      "-v",
      "q",
      "-p:ContinuousIntegrationBuild=true",
      `-p:TemplateStagingDir=${templateOut}/`,
    ]),
    ...sbomSteps(root, projects, packages),
  ];
}

export async function runPack(root: string): Promise<RunResult> {
  return runSteps(await packSteps(await readPackContext(root)));
}
