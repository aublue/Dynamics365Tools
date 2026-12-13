// SPDX-License-Identifier: AGPL-3.0-only
import { parse } from "yaml";

/** The files the dev containers must stay in sync with, as text. */
export interface DevcontainerSources {
  /** `global.json`. */
  readonly globalJson: string;
  /** `.nvmrc`. */
  readonly nvmrc: string;
  /** `container/Containerfile`, whose first stage builds with the same SDK image. */
  readonly serverContainerfile: string;
  /** `.github/workflows/ci.yml`, which pins OpenTofu for the infrastructure job. */
  readonly ciWorkflow: string;
  /** `.devcontainer/Containerfile`. */
  readonly containerfile: string;
  /** `templates/dataverse-project/.devcontainer/Containerfile`. */
  readonly templateContainerfile: string;
  /** The `devcontainer.json` files by path. */
  readonly configs: Readonly<Record<string, string>>;
}

type Json = Record<string, unknown>;

const SECRET_NAME = /PASSWORD|SECRET|TOKEN|KEY/i;
const LOCAL_ENV = /^\$\{localEnv:[A-Za-z0-9_]+\}$/;

const asRecord = (value: unknown): Json =>
  typeof value === "object" && value !== null && !Array.isArray(value) ? (value as Json) : {};

/** The image of the first `FROM` line (flags such as `--platform` skipped), or an empty string. */
export function firstImage(containerfile: string): string {
  const from = containerfile
    .split("\n")
    .map((line) => line.trim().split(/\s+/))
    .find(([keyword]) => String(keyword).toUpperCase() === "FROM");
  return from?.slice(1).find((arg) => !arg.startsWith("--")) ?? "";
}

/** The default value of `ARG name=value`, or `undefined` when the file has no such line. */
export function argDefault(containerfile: string, name: string): string | undefined {
  const pattern = new RegExp(`^\\s*ARG\\s+${name}=(\\S+)\\s*$`, "im");
  return pattern.exec(containerfile)?.[1];
}

function imageProblems(sources: DevcontainerSources): string[] {
  const image = firstImage(sources.containerfile);
  const server = firstImage(sources.serverContainerfile);
  const sdk = String(asRecord(asRecord(JSON.parse(sources.globalJson))["sdk"])["version"]);
  const band = sdk.split(".").slice(0, 2).join(".");
  const rules: [boolean, string][] = [
    [!/@sha256:[0-9a-f]{64}$/.test(image), `base image is not pinned by digest: ${image}`],
    [image !== server, `base image ${image} differs from the SDK image of container/Containerfile`],
    [
      !image.includes(`:${band}@`),
      `base image ${image} does not match the SDK ${sdk} of global.json`,
    ],
  ];
  return rules.filter(([violated]) => violated).map(([, message]) => message);
}

function toolProblems(sources: DevcontainerSources): string[] {
  const nvmrc = sources.nvmrc.trim();
  const node = argDefault(sources.containerfile, "NODE_VERSION") ?? "";
  const infra = asRecord(
    asRecord(asRecord(asRecord(parse(sources.ciWorkflow))["jobs"])["infra"])["env"],
  );
  const tofu = argDefault(sources.containerfile, "TOFU_VERSION");
  const tofuSha = argDefault(sources.containerfile, "TOFU_SHA256_AMD64");
  const rules: [boolean, string][] = [
    [
      node !== nvmrc && !node.startsWith(`${nvmrc}.`),
      `Node ${node} does not match .nvmrc ${nvmrc}`,
    ],
    [tofu !== infra["TOFU_VERSION"], `OpenTofu ${String(tofu)} differs from the CI pin`],
    [tofuSha !== infra["TOFU_SHA256"], "the OpenTofu checksum differs from the CI pin"],
    [
      sources.templateContainerfile !== sources.containerfile,
      "the template Containerfile differs from .devcontainer/Containerfile",
    ],
  ];
  return rules.filter(([violated]) => violated).map(([, message]) => message);
}

function bakedSecrets(config: Json): string[] {
  return ["containerEnv", "remoteEnv"].flatMap((field) =>
    Object.entries(asRecord(config[field]))
      .filter(([name, value]) => SECRET_NAME.test(name) && !LOCAL_ENV.test(String(value)))
      .map(([name]) => `${field}.${name} must come from \${localEnv:...}, not a literal value`),
  );
}

/** Problems of one `devcontainer.json`. */
export function configProblems(path: string, content: string): string[] {
  const config = asRecord(JSON.parse(content));
  const user = String(config["remoteUser"]);
  const rules: [boolean, string][] = [
    [
      asRecord(config["build"])["dockerfile"] !== "Containerfile",
      "build.dockerfile must be Containerfile",
    ],
    [["undefined", "root"].includes(user), "remoteUser must be a non-root user"],
    [
      !String(config["postCreateCommand"]).startsWith("dotnet tool restore && "),
      "postCreateCommand must restore the .NET tools and the npm packages",
    ],
  ];
  return [
    ...rules.filter(([violated]) => violated).map(([, message]) => message),
    ...bakedSecrets(config),
  ].map((message) => `${path}: ${message}`);
}

/** Checks that the dev containers use the pinned toolchain of the repository; returns all findings. */
export function checkDevcontainers(sources: DevcontainerSources): string[] {
  return [
    ...[...imageProblems(sources), ...toolProblems(sources)].map(
      (message) => `.devcontainer/Containerfile: ${message}`,
    ),
    ...Object.entries(sources.configs).flatMap(([path, content]) => configProblems(path, content)),
  ];
}
