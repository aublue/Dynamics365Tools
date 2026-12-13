// SPDX-License-Identifier: AGPL-3.0-only
import { readFile } from "node:fs/promises";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import {
  argDefault,
  checkDevcontainers,
  configProblems,
  firstImage,
  type DevcontainerSources,
} from "../src/devcontainer.ts";
import { lintWorkflow } from "../src/workflows.ts";

const D = `@sha256:${"a".repeat(64)}`;
const IMAGE = `mcr.example/sdk:11.0${D}`;
const DEV = `# c\nFROM ${IMAGE}\nARG NODE_VERSION=26.15.0\nARG TOFU_VERSION=1.13.11\nARG TOFU_SHA256_AMD64=abc\nUSER dev\n`;
const CONFIG = {
  build: { dockerfile: "Containerfile" },
  remoteUser: "dev",
  postCreateCommand: "dotnet tool restore && npm ci",
  remoteEnv: { DVT_CLIENT_SECRET: "${localEnv:DVT_CLIENT_SECRET}", MODE: "x" },
  containerEnv: { DOTNET_NOLOGO: "1" },
};
const json = (value: unknown): string => JSON.stringify(value);

function sources(overrides: Partial<DevcontainerSources> = {}): DevcontainerSources {
  return {
    globalJson: json({ sdk: { version: "11.0.100" } }),
    nvmrc: "26\n",
    serverContainerfile: `FROM --platform=x ${IMAGE} AS build\nFROM rt${D}\n`,
    ciWorkflow:
      "jobs:\n  check:\n    env:\n      TOFU_VERSION: 9\n  infra:\n    env:\n      TOFU_VERSION: 1.13.11\n      TOFU_SHA256: abc\n",
    containerfile: DEV,
    templateContainerfile: DEV,
    configs: { "a.json": json(CONFIG) },
    ...overrides,
  };
}

const P = ".devcontainer/Containerfile: ";

describe("firstImage and argDefault", () => {
  it("reads the first FROM image, skipping flags and comments", () => {
    expect(firstImage("# FROM x\n  from --platform=a  img:1 AS b\nFROM other\n")).toBe("img:1");
    expect(firstImage("FROM\timg:2\n")).toBe("img:2");
    expect(firstImage("RUN x\n")).toBe("");
    expect(firstImage("FROM --platform=a\n")).toBe("");
  });

  it("reads the default of an ARG line", () => {
    expect(argDefault("ARG A=1\n  arg  B=2  \nARG BC=3\n", "B")).toBe("2");
    expect(argDefault("ARG A=1\n", "B")).toBeUndefined();
    expect(argDefault("ARG AB=1\n", "B")).toBeUndefined();
    expect(argDefault("ARG B\n", "B")).toBeUndefined();
    expect(argDefault("ARG B=1 C=2\n", "B")).toBeUndefined();
    expect(argDefault("RUN ARG B=1\n", "B")).toBeUndefined();
  });
});

describe("checkDevcontainers", () => {
  it("accepts dev containers in sync with the repository pins", () => {
    expect(checkDevcontainers(sources())).toEqual([]);
    expect(checkDevcontainers(sources({ nvmrc: "26.15.0" }))).toEqual([]);
  });

  it("requires a digest-pinned base image equal to the server build image", () => {
    const unpinned = DEV.replace(D, "");
    expect(
      checkDevcontainers(sources({ containerfile: unpinned, templateContainerfile: unpinned })),
    ).toEqual([
      `${P}base image is not pinned by digest: mcr.example/sdk:11.0`,
      `${P}base image mcr.example/sdk:11.0 differs from the SDK image of container/Containerfile`,
      `${P}base image mcr.example/sdk:11.0 does not match the SDK 11.0.100 of global.json`,
    ]);
    const short = DEV.replace(D, D.slice(0, -1));
    expect(
      checkDevcontainers(sources({ containerfile: short, templateContainerfile: short })),
    ).toHaveLength(2);
    const upper = DEV.replace(D, D.replace("aa", "AA"));
    expect(
      checkDevcontainers(sources({ containerfile: upper, templateContainerfile: upper })),
    ).toHaveLength(2);
    const suffix = DEV.replace(D, `${D}x`);
    expect(
      checkDevcontainers(sources({ containerfile: suffix, templateContainerfile: suffix })),
    ).toHaveLength(2);
    expect(checkDevcontainers(sources({ serverContainerfile: `FROM rt${D}\n` }))).toEqual([
      `${P}base image ${IMAGE} differs from the SDK image of container/Containerfile`,
    ]);
  });

  it("requires the SDK band of global.json", () => {
    expect(
      checkDevcontainers(sources({ globalJson: json({ sdk: { version: "12.0.100" } }) })),
    ).toEqual([`${P}base image ${IMAGE} does not match the SDK 12.0.100 of global.json`]);
    expect(
      checkDevcontainers(sources({ globalJson: json({ sdk: { version: "11.0.300" } }) })),
    ).toEqual([]);
    expect(checkDevcontainers(sources({ globalJson: json({ sdk: { version: "1.0" } }) }))).toEqual([
      `${P}base image ${IMAGE} does not match the SDK 1.0 of global.json`,
    ]);
  });

  it("requires Node from .nvmrc", () => {
    expect(checkDevcontainers(sources({ nvmrc: "24\n" }))).toEqual([
      `${P}Node 26.15.0 does not match .nvmrc 24`,
    ]);
    expect(checkDevcontainers(sources({ nvmrc: "2" }))).toHaveLength(1);
    const noNode = DEV.replace(/ARG NODE.*\n/, "");
    expect(
      checkDevcontainers(sources({ containerfile: noNode, templateContainerfile: noNode })),
    ).toEqual([`${P}Node  does not match .nvmrc 26`]);
  });

  it("requires the OpenTofu version and checksum of the CI infrastructure job", () => {
    const ci = sources().ciWorkflow;
    expect(checkDevcontainers(sources({ ciWorkflow: ci.replace("1.13.11", "1.13.12") }))).toEqual([
      `${P}OpenTofu 1.13.11 differs from the CI pin`,
    ]);
    expect(checkDevcontainers(sources({ ciWorkflow: ci.replace(": abc", ": abd") }))).toEqual([
      `${P}the OpenTofu checksum differs from the CI pin`,
    ]);
    const noTofu = DEV.replace(/ARG TOFU.*\n/g, "");
    expect(
      checkDevcontainers(sources({ containerfile: noTofu, templateContainerfile: noTofu })),
    ).toEqual([
      `${P}OpenTofu undefined differs from the CI pin`,
      `${P}the OpenTofu checksum differs from the CI pin`,
    ]);
    expect(checkDevcontainers(sources({ ciWorkflow: "jobs: {}\n" }))).toHaveLength(2);
  });

  it("requires the template Containerfile to equal the repository one", () => {
    expect(checkDevcontainers(sources({ templateContainerfile: `${DEV}\n` }))).toEqual([
      `${P}the template Containerfile differs from .devcontainer/Containerfile`,
    ]);
  });

  it("checks every devcontainer.json with its path", () => {
    const bad = json({ ...CONFIG, remoteUser: "root" });
    expect(checkDevcontainers(sources({ configs: { "a.json": bad, "b.json": bad } }))).toEqual([
      "a.json: remoteUser must be a non-root user",
      "b.json: remoteUser must be a non-root user",
    ]);
  });
});

describe("configProblems", () => {
  const problems = (config: unknown): string[] => configProblems("c.json", json(config));

  it("accepts a compliant configuration and one without environment sections", () => {
    expect(problems(CONFIG)).toEqual([]);
    expect(problems({ ...CONFIG, remoteEnv: undefined, containerEnv: undefined })).toEqual([]);
    expect(problems({ ...CONFIG, remoteEnv: null, containerEnv: ["A_SECRET=x"] })).toEqual([]);
    expect(problems({ ...CONFIG, build: null })).toEqual([
      "c.json: build.dockerfile must be Containerfile",
    ]);
    expect(configProblems("n.json", "null")).toHaveLength(3);
    expect(
      problems({ ...CONFIG, postCreateCommand: "dotnet tool restore && npm install" }),
    ).toEqual([]);
  });

  it("requires the Containerfile of the folder", () => {
    expect(problems({ ...CONFIG, build: { dockerfile: "Dockerfile" } })).toEqual([
      "c.json: build.dockerfile must be Containerfile",
    ]);
    expect(problems({ ...CONFIG, build: undefined })).toHaveLength(1);
    expect(problems({ ...CONFIG, build: ["Containerfile"] })).toHaveLength(1);
  });

  it("requires a non-root remote user", () => {
    expect(problems({ ...CONFIG, remoteUser: undefined })).toEqual([
      "c.json: remoteUser must be a non-root user",
    ]);
    expect(problems({ ...CONFIG, remoteUser: "root" })).toHaveLength(1);
  });

  it("requires the restore in postCreateCommand", () => {
    const message = ["c.json: postCreateCommand must restore the .NET tools and the npm packages"];
    expect(problems({ ...CONFIG, postCreateCommand: "npm ci" })).toEqual(message);
    expect(problems({ ...CONFIG, postCreateCommand: "dotnet tool restore" })).toEqual(message);
    expect(problems({ ...CONFIG, postCreateCommand: "x; dotnet tool restore && npm ci" })).toEqual(
      message,
    );
    expect(problems({ ...CONFIG, postCreateCommand: undefined })).toEqual(message);
  });

  it("rejects secret-like variables with literal values", () => {
    expect(
      problems({
        ...CONFIG,
        remoteEnv: { MY_PASSWORD: "p", API_TOKEN: "${localEnv:A} x", OK_SECRET: "${localEnv:B}" },
        containerEnv: { signing_key: "k", MODE: "x" },
      }),
    ).toEqual([
      "c.json: containerEnv.signing_key must come from ${localEnv:...}, not a literal value",
      "c.json: remoteEnv.MY_PASSWORD must come from ${localEnv:...}, not a literal value",
      "c.json: remoteEnv.API_TOKEN must come from ${localEnv:...}, not a literal value",
    ]);
    expect(problems({ ...CONFIG, remoteEnv: { A_SECRET: "x${localEnv:B}" } })).toHaveLength(1);
    expect(problems({ ...CONFIG, remoteEnv: { A_SECRET: "${localEnv:B-C}" } })).toHaveLength(1);
    expect(problems({ ...CONFIG, remoteEnv: { A_SECRET: "${containerEnv:B}" } })).toHaveLength(1);
  });
});

describe("repository dev containers", () => {
  const root = join(import.meta.dirname, "..", "..", "..");
  const read = (path: string): Promise<string> => readFile(join(root, path), "utf8");

  it("are built by the nightly workflow, which passes the workflow lint", async () => {
    const nightly = await read(".github/workflows/nightly.yml");
    expect(lintWorkflow("nightly.yml", nightly)).toEqual([]);
    expect(nightly).toContain("npx devcontainer build --workspace-folder . ");
    expect(nightly).toContain(
      "npx devcontainer build --workspace-folder templates/dataverse-project",
    );
  });

  it("are in sync with global.json, .nvmrc, the server image and the CI OpenTofu pin", async () => {
    const configs = [
      ".devcontainer/devcontainer.json",
      "templates/dataverse-project/.devcontainer/devcontainer.json",
    ];
    const findings = checkDevcontainers({
      globalJson: await read("global.json"),
      nvmrc: await read(".nvmrc"),
      serverContainerfile: await read("container/Containerfile"),
      ciWorkflow: await read(".github/workflows/ci.yml"),
      containerfile: await read(".devcontainer/Containerfile"),
      templateContainerfile: await read("templates/dataverse-project/.devcontainer/Containerfile"),
      configs: Object.fromEntries(
        await Promise.all(configs.map(async (path) => [path, await read(path)] as const)),
      ),
    });
    expect(findings).toEqual([]);
  });
});
