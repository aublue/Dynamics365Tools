// SPDX-License-Identifier: AGPL-3.0-only
import { mkdtemp, readFile, rm, stat, writeFile } from "node:fs/promises";
import { homedir, tmpdir } from "node:os";
import { join } from "node:path";
import { configProblems } from "./devcontainer.ts";
import {
  findNpmPackages,
  packSteps,
  PACKAGES_DIR,
  readPackContext,
  type PackContext,
} from "./pack.ts";
import {
  localTarballManifest,
  tarballName,
  type Dependencies,
  type Manifest,
} from "./packaging.ts";
import { commandStep, runSteps, type RunResult, type Step } from "./runner.ts";

/** Folder of the smoke project: created outside the repository so no repository file applies to it. */
export interface SmokeLayout {
  readonly work: string;
  readonly hive: string;
  readonly project: string;
  readonly nugetPackages: string;
  /** Private .NET CLI home: the tool resolver cache must not remember packages of a removed smoke folder. */
  readonly dotnetHome: string;
}

export function smokeLayout(work: string): SmokeLayout {
  return {
    work,
    hive: join(work, "template-hive"),
    project: join(work, "project"),
    nugetPackages: join(work, "nuget-packages"),
    dotnetHome: join(work, "dotnet-home"),
  };
}

/**
 * NuGet configuration of the smoke project: D365Tools packages only from the local feed, everything else from
 * nuget.org, which is not contacted for packages already in the user's package folder (a read-only fallback). The
 * packages of the run go to a private folder, so a rebuilt package with the same version is never stale.
 */
export function smokeNugetConfig(feed: string, fallback: string): string {
  return `<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="${feed}" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="local">
      <package pattern="D365Tools.*" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
  <fallbackPackageFolders>
    <add key="user" value="${fallback}" />
  </fallbackPackageFolders>
</configuration>
`;
}

/** The scope never resolves against a registry: every own package comes from a local tarball. */
export const SMOKE_NPMRC = "@d365tools:registry=http://127.0.0.1:9/\n";

/**
 * Environment of the smoke commands: private NuGet package folder and .NET CLI home, no CI mode (no lock files exist
 * yet).
 */
export function smokeEnv(base: NodeJS.ProcessEnv, layout: SmokeLayout): NodeJS.ProcessEnv {
  return {
    ...base,
    NUGET_PACKAGES: layout.nugetPackages,
    DOTNET_CLI_HOME: layout.dotnetHome,
    CI: "",
    GITHUB_ACTIONS: "",
    DOTNET_CLI_TELEMETRY_OPTOUT: "1",
    DOTNET_NOLOGO: "1",
  };
}

const MANIFESTS = ["package.json", join("frontend", "package.json"), join("pcf", "package.json")];

/** Points the project's package.json files at the local tarballs; the root also overrides transitive ones. */
export async function useLocalTarballs(project: string, tarballs: Dependencies): Promise<void> {
  for (const file of MANIFESTS) {
    const path = join(project, file);
    const manifest = JSON.parse(await readFile(path, "utf8")) as Manifest;
    const local = localTarballManifest(manifest, tarballs);
    const result = file === "package.json" ? { ...local, overrides: tarballs } : local;
    await writeFile(path, `${JSON.stringify(result, null, 2)}\n`);
  }
}

/** Checks that the created project has the template's dev container and that its configuration passes the check. */
export async function checkProjectDevcontainer(project: string): Promise<string> {
  const folder = join(project, ".devcontainer");
  // A file without extension can end up as a folder in a NuGet package; only a file counts.
  if (!(await stat(join(folder, "Containerfile"))).isFile()) {
    throw new Error(".devcontainer/Containerfile is not a file");
  }
  // Stryker disable next-line StringLiteral: equivalent, JSON.parse also reads the Buffer an empty encoding returns.
  const config = await readFile(join(folder, "devcontainer.json"), "utf8");
  const findings = configProblems(".devcontainer/devcontainer.json", config);
  if (findings.length > 0) {
    throw new Error(findings.join("\n"));
  }
  return "";
}

const PLUGIN_ASSEMBLY = join("backend", "Plugins", "bin", "Release", "net462", "Acme.Plugins.dll");

/** Creates a project from the packed template and builds and tests it against the local packages only. */
export async function smokeSteps(
  context: PackContext,
  layout: SmokeLayout,
  env: NodeJS.ProcessEnv,
): Promise<Step[]> {
  const feed = join(context.root, PACKAGES_DIR);
  const tarballs = Object.fromEntries(
    (await findNpmPackages(context.root)).map((pkg) => {
      const name = String(pkg.manifest["name"]);
      return [name, `file:${join(feed, tarballName(name, context.version))}`];
    }),
  );
  const options = { cwd: layout.project, env };
  const run = (name: string, command: string, args: readonly string[]): Step =>
    commandStep(`smoke ${name}`, command, args, options);
  return [
    commandStep(
      "smoke template install",
      "dotnet",
      [
        "new",
        "install",
        join(feed, `D365Tools.Templates.${context.version}.nupkg`),
        "--debug:custom-hive",
        layout.hive,
      ],
      { cwd: layout.work, env },
    ),
    commandStep(
      "smoke template create",
      "dotnet",
      ["new", "dataverse-project", "-o", layout.project, "--debug:custom-hive", layout.hive],
      { cwd: layout.work, env },
    ),
    {
      name: "smoke local feeds",
      run: async () => {
        await writeFile(
          join(layout.project, "nuget.config"),
          smokeNugetConfig(feed, join(homedir(), ".nuget", "packages")),
        );
        await writeFile(join(layout.project, ".npmrc"), SMOKE_NPMRC);
        await useLocalTarballs(layout.project, tarballs);
        return "";
      },
    },
    { name: "smoke dev container", run: () => checkProjectDevcontainer(layout.project) },
    run("npm install", "npm", ["install", "--prefer-offline", "--no-audit", "--no-fund"]),
    run("tool restore", "dotnet", ["tool", "restore"]),
    run("gen:check", "npm", ["run", "--silent", "gen:check"]),
    run("plug-in build", "dotnet", ["build", join("backend", "Plugins"), "-c", "Release"]),
    run("plug-in tests", "dotnet", ["test", join("backend", "Plugins.Tests")]),
    run("registration manifest", "dotnet", [
      "tool",
      "run",
      "dvt",
      "--",
      "plugin",
      "manifest",
      PLUGIN_ASSEMBLY,
      "--out",
      join("backend", "Plugins", "registration.json"),
      "--check",
    ]),
    run("typecheck", "npm", ["run", "--silent", "typecheck"]),
    run("ts tests", "npm", ["run", "--silent", "test"]),
    run("ts build", "npm", ["run", "--silent", "build"]),
  ];
}

/**
 * `npm run pack:smoke`: `pack:all`, then a project from the template in a temporary folder, built and tested with the
 * local NuGet feed and npm tarballs. The folder is removed on success and kept for diagnosis on failure.
 */
export async function runPackSmoke(root: string): Promise<RunResult> {
  const context = await readPackContext(root);
  const layout = smokeLayout(await mkdtemp(join(tmpdir(), "d365tools-smoke-")));
  const steps = [
    ...(await packSteps(context)),
    ...(await smokeSteps(context, layout, smokeEnv(process.env, layout))),
  ];
  const result = await runSteps(steps);
  if (result.steps.every((s) => s.ok)) {
    await rm(layout.work, { recursive: true });
  }
  return result;
}
