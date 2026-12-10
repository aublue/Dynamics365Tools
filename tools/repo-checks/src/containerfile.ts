// SPDX-License-Identifier: AGPL-3.0-only

const SECRET_WORDS = ["PASSWORD", "SECRET", "TOKEN", "KEY"];

interface Instruction {
  readonly keyword: string;
  readonly args: string[];
}

function parse(content: string): Instruction[] {
  return content
    .split("\n")
    .map((line) => line.trim())
    .map((line) => {
      // Stryker disable next-line StringLiteral: equivalent, split always yields a first element.
      const [keyword = "", ...args] = line.split(/\s+/);
      return { keyword: keyword.toUpperCase(), args };
    });
}

function isPinned(image: string): boolean {
  // Stryker disable next-line StringLiteral: equivalent, an empty digest fails the pattern like a missing one.
  const [, digest = ""] = image.split("@sha256:");
  return /^[0-9a-f]{64}$/.test(digest);
}

function isSecretAssignment(instruction: Instruction): boolean {
  // Stryker disable next-line StringLiteral: equivalent, split always yields a first element.
  const [name = "", ...rest] = (instruction.args[0] ?? "").split("=");
  return (
    (instruction.keyword === "ENV" || instruction.keyword === "ARG") &&
    rest.join("") !== "" &&
    SECRET_WORDS.some((word) => name.toUpperCase().includes(word))
  );
}

/** Minimal lint of a Containerfile; returns one finding per violated rule. */
export function lintContainerfile(path: string, content: string): string[] {
  const all = parse(content);
  const of = (keyword: string): Instruction[] => all.filter((i) => i.keyword === keyword);
  // Stryker disable next-line StringLiteral: equivalent, an empty image is reported as unpinned either way.
  const images = of("FROM").map((i) => i.args.find((arg) => !arg.startsWith("--")) ?? "");
  const user = of("USER").at(-1)?.args[0] ?? "root";
  const rules: [boolean, string][] = [
    [images.length < 2, "expected a multi-stage build (at least two FROM lines)"],
    // Stryker disable next-line StringLiteral: equivalent, split always yields a first element.
    [["root", "0"].includes(user.split(":")[0] ?? ""), "the final stage must set a non-root USER"],
    [
      of("ADD").some((i) => i.args.some((arg) => arg.includes("://"))),
      "ADD of a URL is not allowed",
    ],
    [all.some(isSecretAssignment), "secret-like value set in ENV or ARG"],
    [
      // Stryker disable next-line StringLiteral: equivalent, an empty first argument is not the exec form.
      !of("ENTRYPOINT").some((i) => (i.args[0] ?? "").startsWith("[")),
      "ENTRYPOINT must use the exec form",
    ],
  ];
  return [
    ...images
      .filter((image) => !isPinned(image))
      .map((image) => `${path}: base image is not pinned by digest: ${image}`),
    ...rules.filter(([violated]) => violated).map(([, message]) => `${path}: ${message}`),
  ];
}
