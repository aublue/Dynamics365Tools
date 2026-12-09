// SPDX-License-Identifier: AGPL-3.0-only
import { readFile } from "node:fs/promises";
import { join } from "node:path";

export const SPDX_EXTENSIONS = [".cs", ".ts", ".tsx", ".js", ".mjs", ".ps1", ".sh", ".tf", ".css"];
export const SPDX_HEADER_LINES = 5;
// Tests of MIT libraries are MIT as well.
const MIT_FOLDERS = [
  "src/runtime/",
  "src/testing/",
  "templates/",
  "tests/runtime/",
  "tests/testing/",
];

/** The license id a file must carry; `undefined` means any id is accepted (spikes). */
export function expectedLicense(path: string): string | undefined {
  if (path.startsWith("spikes/")) {
    return undefined;
  }
  if (/(^|\/)(generated|Generated)\//.test(path)) {
    return "MIT";
  }
  return MIT_FOLDERS.some((folder) => path.startsWith(folder)) ? "MIT" : "AGPL-3.0-only";
}

export function needsSpdx(path: string): boolean {
  return SPDX_EXTENSIONS.some((extension) => path.endsWith(extension));
}

/** The SPDX id in the first lines of a file, if any. */
export function findSpdxId(content: string): string | undefined {
  const head = content.split("\n", SPDX_HEADER_LINES).join("\n");
  return /SPDX-License-Identifier:\s*([A-Za-z0-9.+-]+)/.exec(head)?.[1];
}

export function checkSpdxContent(path: string, content: string): string | undefined {
  const id = findSpdxId(content);
  if (id === undefined) {
    return `${path}: missing SPDX-License-Identifier in the first ${String(SPDX_HEADER_LINES)} lines`;
  }
  const expected = expectedLicense(path);
  if (expected !== undefined && id !== expected) {
    return `${path}: SPDX id ${id} does not match its folder (expected ${expected})`;
  }
  return undefined;
}

/** Checks the given repo-relative files (typically `git ls-files`); returns all findings. */
export async function checkSpdx(repoRoot: string, files: readonly string[]): Promise<string[]> {
  const findings: string[] = [];
  for (const file of files.filter(needsSpdx)) {
    const content = await readFile(join(repoRoot, file), "utf8");
    const finding = checkSpdxContent(file, content);
    if (finding !== undefined) {
      findings.push(finding);
    }
  }
  return findings;
}
