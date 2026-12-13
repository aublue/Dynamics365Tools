// SPDX-License-Identifier: AGPL-3.0-only
import { mkdtemp, readdir, readFile, rm } from "node:fs/promises";
import { homedir, tmpdir } from "node:os";
import { join } from "node:path";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { CommandOptions, Step } from "../src/runner.ts";
import { createFixtureRepo, writeFiles } from "./pack-fixture.ts";

const recorded = vi.hoisted(() => new Map<string, unknown[]>());
const effects = vi.hoisted(() => new Map<string, () => Promise<void>>());

vi.mock("../src/runner.ts", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../src/runner.ts")>()),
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

const smoke = await import("../src/pack-smoke.ts");

let root = "";
let temp = "";
const originalTmp = process.env["TMPDIR"];
beforeEach(async () => {
  recorded.clear();
  effects.clear();
  root = await createFixtureRepo();
  temp = await mkdtemp(join(tmpdir(), "pack-smoke-"));
});
afterEach(async () => {
  if (originalTmp === undefined) {
    delete process.env["TMPDIR"];
  } else {
    process.env["TMPDIR"] = originalTmp;
  }
  await rm(root, { recursive: true, force: true });
  await rm(temp, { recursive: true, force: true });
});

const DEVCONTAINER = JSON.stringify({
  build: { dockerfile: "Containerfile" },
  remoteUser: "dev",
  postCreateCommand: "dotnet tool restore && npm install",
});

const PROJECT_FILES = {
  "package.json": JSON.stringify({ name: "p", devDependencies: { vitest: "5.1.2" } }),
  "frontend/package.json": JSON.stringify({ dependencies: { "@d365tools/pkg": "1.2.3" } }),
  "pcf/package.json": JSON.stringify({ devDependencies: { "@d365tools/fake": "1.2.3" } }),
  ".devcontainer/Containerfile": "FROM x\n",
  ".devcontainer/devcontainer.json": DEVCONTAINER,
};

describe("layout and configuration", () => {
  it("places everything below the work folder", () => {
    expect(smoke.smokeLayout("/w")).toEqual({
      work: "/w",
      hive: "/w/template-hive",
      project: "/w/project",
      nugetPackages: "/w/nuget-packages",
      dotnetHome: "/w/dotnet-home",
    });
  });

  it("maps D365Tools packages to the local feed and uses the user's packages as fallback", () => {
    const config = smoke.smokeNugetConfig("/feed", "/home/u/.nuget/packages");

    expect(config).toContain('<add key="local" value="/feed" />');
    expect(config).toContain(
      '<packageSource key="local">\n      <package pattern="D365Tools.*" />\n    </packageSource>',
    );
    expect(config).toContain(
      '<packageSource key="nuget.org">\n      <package pattern="*" />\n    </packageSource>',
    );
    expect(config).toContain(
      '<fallbackPackageFolders>\n    <add key="user" value="/home/u/.nuget/packages" />',
    );
    expect(config).toMatch(/^<\?xml[\s\S]*<clear \/>[\s\S]*<\/configuration>\n$/);
  });

  it("never resolves the own scope against a registry", () => {
    expect(smoke.SMOKE_NPMRC).toBe("@d365tools:registry=http://127.0.0.1:9/\n");
  });

  it("uses a private package folder and no CI mode", () => {
    expect(smoke.smokeEnv({ PATH: "/bin", CI: "true" }, smoke.smokeLayout("/w"))).toEqual({
      PATH: "/bin",
      NUGET_PACKAGES: "/w/nuget-packages",
      DOTNET_CLI_HOME: "/w/dotnet-home",
      CI: "",
      GITHUB_ACTIONS: "",
      DOTNET_CLI_TELEMETRY_OPTOUT: "1",
      DOTNET_NOLOGO: "1",
    });
  });

  it("points the manifests at the tarballs and overrides them at the root", async () => {
    await writeFiles(temp, PROJECT_FILES);
    const tarballs = { "@d365tools/pkg": "file:/f/pkg.tgz", "@d365tools/fake": "file:/f/fake.tgz" };

    await smoke.useLocalTarballs(temp, tarballs);

    const json = async (file: string): Promise<unknown> =>
      JSON.parse(await readFile(join(temp, file), "utf8")) as unknown;
    expect(await json("package.json")).toEqual({
      name: "p",
      devDependencies: { vitest: "5.1.2" },
      overrides: tarballs,
    });
    expect(await json("frontend/package.json")).toEqual({
      dependencies: { "@d365tools/pkg": "file:/f/pkg.tgz" },
    });
    expect(await json("pcf/package.json")).toEqual({
      devDependencies: { "@d365tools/fake": "file:/f/fake.tgz" },
    });
    expect(await readFile(join(temp, "pcf/package.json"), "utf8")).toMatch(
      /^\{\n {2}"dev[\s\S]*\}\n$/,
    );
  });
});

describe("smokeSteps", () => {
  it("creates, builds and tests a project with the local packages", async () => {
    const layout = smoke.smokeLayout("/w");
    const env = { PATH: "/bin" };

    const steps = await smoke.smokeSteps({ root, version: "1.2.3" }, layout, env);

    const options = { cwd: "/w/project", env };
    const feed = join(root, "artifacts", "packages");
    expect(steps.map((s) => s.name)).toEqual([
      "smoke template install",
      "smoke template create",
      "smoke local feeds",
      "smoke dev container",
      "smoke npm install",
      "smoke tool restore",
      "smoke gen:check",
      "smoke plug-in build",
      "smoke plug-in tests",
      "smoke registration manifest",
      "smoke typecheck",
      "smoke ts tests",
      "smoke ts build",
    ]);
    expect(Object.fromEntries(recorded)).toEqual({
      "smoke template install": [
        "dotnet",
        "new",
        "install",
        join(feed, "D365Tools.Templates.1.2.3.nupkg"),
        "--debug:custom-hive",
        "/w/template-hive",
        { cwd: "/w", env },
      ],
      "smoke template create": [
        "dotnet",
        "new",
        "dataverse-project",
        "-o",
        "/w/project",
        "--debug:custom-hive",
        "/w/template-hive",
        { cwd: "/w", env },
      ],
      "smoke npm install": [
        "npm",
        "install",
        "--prefer-offline",
        "--no-audit",
        "--no-fund",
        options,
      ],
      "smoke tool restore": ["dotnet", "tool", "restore", options],
      "smoke gen:check": ["npm", "run", "--silent", "gen:check", options],
      "smoke plug-in build": ["dotnet", "build", "backend/Plugins", "-c", "Release", options],
      "smoke plug-in tests": ["dotnet", "test", "backend/Plugins.Tests", options],
      "smoke registration manifest": [
        "dotnet",
        "tool",
        "run",
        "dvt",
        "--",
        "plugin",
        "manifest",
        "backend/Plugins/bin/Release/net462/Acme.Plugins.dll",
        "--out",
        "backend/Plugins/registration.json",
        "--check",
        options,
      ],
      "smoke typecheck": ["npm", "run", "--silent", "typecheck", options],
      "smoke ts tests": ["npm", "run", "--silent", "test", options],
      "smoke ts build": ["npm", "run", "--silent", "build", options],
    });
  });

  it("writes the local feeds into the created project", async () => {
    const layout = smoke.smokeLayout(temp);
    await writeFiles(layout.project, PROJECT_FILES);
    const steps = await smoke.smokeSteps({ root, version: "1.2.3" }, layout, {});

    expect(await steps.find((s) => s.name === "smoke local feeds")?.run()).toBe("");

    const feed = join(root, "artifacts", "packages");
    expect(await readFile(join(layout.project, "nuget.config"), "utf8")).toBe(
      smoke.smokeNugetConfig(feed, join(homedir(), ".nuget", "packages")),
    );
    expect(await readFile(join(layout.project, ".npmrc"), "utf8")).toBe(smoke.SMOKE_NPMRC);
    expect(JSON.parse(await readFile(join(layout.project, "package.json"), "utf8"))).toEqual(
      expect.objectContaining({
        overrides: {
          "@d365tools/pkg": `file:${join(feed, "d365tools-pkg-1.2.3.tgz")}`,
          "@d365tools/fake": `file:${join(feed, "d365tools-fake-1.2.3.tgz")}`,
        },
      }),
    );
  });
});

describe("checkProjectDevcontainer", () => {
  it("accepts the dev container of the created project", async () => {
    await writeFiles(temp, PROJECT_FILES);

    expect(await smoke.checkProjectDevcontainer(temp)).toBe("");
  });

  it("fails when the Containerfile or the configuration is missing", async () => {
    await writeFiles(temp, { ".devcontainer/devcontainer.json": DEVCONTAINER });
    await expect(smoke.checkProjectDevcontainer(temp)).rejects.toThrow(/Containerfile/);
    await rm(join(temp, ".devcontainer"), { recursive: true });
    await writeFiles(temp, { ".devcontainer/Containerfile": "FROM x\n" });
    await expect(smoke.checkProjectDevcontainer(temp)).rejects.toThrow(/devcontainer\.json/);
  });

  it("fails when the Containerfile was packed as a folder", async () => {
    await writeFiles(temp, {
      ".devcontainer/Containerfile/.devcontainer/Containerfile": "FROM x\n",
      ".devcontainer/devcontainer.json": DEVCONTAINER,
    });

    await expect(smoke.checkProjectDevcontainer(temp)).rejects.toThrow(
      new Error(".devcontainer/Containerfile is not a file"),
    );
  });

  it("reports every problem of the configuration", async () => {
    await writeFiles(temp, {
      ".devcontainer/Containerfile": "FROM x\n",
      ".devcontainer/devcontainer.json": JSON.stringify({ remoteUser: "root" }),
    });

    const error = await smoke.checkProjectDevcontainer(temp).catch((e: unknown) => e);

    expect(error instanceof Error ? error.message : error).toBe(
      [
        ".devcontainer/devcontainer.json: build.dockerfile must be Containerfile",
        ".devcontainer/devcontainer.json: remoteUser must be a non-root user",
        ".devcontainer/devcontainer.json: postCreateCommand must restore the .NET tools and the npm packages",
      ].join("\n"),
    );
  });

  it("runs as a smoke step on the created project", async () => {
    const layout = smoke.smokeLayout(temp);
    const steps = await smoke.smokeSteps({ root, version: "1.2.3" }, layout, {});
    const step = steps.find((s) => s.name === "smoke dev container");

    await expect(step?.run()).rejects.toThrow(/Containerfile/);
    await writeFiles(layout.project, PROJECT_FILES);
    expect(await step?.run()).toBe("");
  });
});

describe("runPackSmoke", () => {
  async function workFolders(): Promise<string[]> {
    return (await readdir(temp)).filter((name) => name.startsWith("d365tools-smoke-"));
  }

  function prepare(): void {
    process.env["TMPDIR"] = temp;
    effects.set("npm compile", () =>
      writeFiles(join(root, "artifacts", "obj", "npm", "compiled"), {
        "runtime/ts/pkg/src/index.js": "",
        "testing/ts/fake/src/index.js": "",
      }),
    );
    effects.set("smoke template create", async () => {
      const [work = ""] = await workFolders();
      await writeFiles(join(temp, work, "project"), PROJECT_FILES);
    });
  }

  it("removes the work folder after a green run", async () => {
    prepare();

    const result = await smoke.runPackSmoke(root);

    expect(result.steps.filter((s) => !s.ok)).toEqual([]);
    expect(result.steps.at(-1)?.name).toBe("smoke ts build");
    expect(await workFolders()).toEqual([]);
    const options = recorded.get("smoke tool restore")?.[3] as CommandOptions;
    expect(options.cwd).toMatch(/d365tools-smoke-[^/]+\/project$/);
    expect(options.env?.["CI"]).toBe("");
    expect(options.env?.["NUGET_PACKAGES"]).toMatch(/d365tools-smoke-[^/]+\/nuget-packages$/);
  });

  it("keeps the work folder for diagnosis when a step fails", async () => {
    prepare();
    effects.set("smoke plug-in tests", () => Promise.reject(new Error("red")));

    const result = await smoke.runPackSmoke(root);

    expect(result.steps.at(-1)).toEqual(
      expect.objectContaining({ name: "smoke plug-in tests", ok: false, output: "red" }),
    );
    expect(await workFolders()).toHaveLength(1);
  });
});
